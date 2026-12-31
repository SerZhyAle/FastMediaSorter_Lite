#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1513: Bounded async Share Manager peer-copy job coordinator (REMOTE-CONTROL 0.38 rule 38,
' DEVICE-EXCHANGE 1.54 item JU, SHARE-SESSION 1.4 rules 6-10).
'
' Enforces:
'   - max 4 concurrent active jobs, 1 active per (controllerId, jobId)
'   - distinct requestId on active (controllerId, jobId) -> refused/11 busy
'   - duplicate (controllerId, requestId) while active -> deduplicated to running job
'   - pre-admission direct probe before consuming a slot
'   - out-of-band sender-owned status (<= 65536 bytes, paginated completedItems[] & failures[])
'   - top-level folder item verified: true ONLY after every nested file verifies cleanly
'   - out-of-band sender-owned cancel (foreign/unknown/finished -> done/0 cancelled: false)
'   - 10-minute terminal in-memory ring (>= 16 entries)
'   - 5-minute idle controller-timeout auto-abort
'   - immediate mid-job abort on permission watch revocation or local root unshare

''' <summary>Configuration and injectable clock/limits for <see cref="SharePeerCopyJobs"/>.</summary>
Friend NotInheritable Class SharePeerCopyJobsOptions

    Public Property AllowPush As Boolean = True
    Public Property MaxConcurrentJobs As Integer = RemoteControlPeerCopyLimits.MaxConcurrentJobs
    Public Property TerminalRingCapacity As Integer = 32
    Public Property TerminalRetention As TimeSpan = TimeSpan.FromMinutes(RemoteControlPeerCopyLimits.TerminalRetentionMinutes)
    Public Property IdleTimeout As TimeSpan = TimeSpan.FromMinutes(RemoteControlPeerCopyLimits.IdleTimeoutMinutes)
    ' Every small file costs a dozen short round trips, so over the internet the count of lanes sets the speed.
    ' A share that is out of free connections refuses, and the job goes on with the lanes it has.
    Public Property MaxWorkerLanesPerJob As Integer = 4
    Public Property UtcNow As Func(Of DateTimeOffset) = Function() DateTimeOffset.UtcNow
    Public Property EnableBackgroundSweep As Boolean = True
    Public Property SweepInterval As TimeSpan = TimeSpan.FromSeconds(30)
    Public Property Dialer As ISharePeerCopySftpDialer = New SharePeerCopySshNetDialer()
    Public Property Confinement As SharePeerCopyLocalConfinement = New SharePeerCopyLocalConfinement()
    Public Property CancelWaitTimeout As TimeSpan = TimeSpan.FromSeconds(5)

End Class

''' <summary>Per-request execution context supplied when calling <see cref="SharePeerCopyJobs.HandleStartAsync"/>.</summary>
Friend NotInheritable Class SharePeerCopyStartContext

    Public ReadOnly Property ControllerId As String
    Public ReadOnly Property RequestId As String
    Public ReadOnly Property StillPermitted As Func(Of Boolean)
    Public ReadOnly Property PermissionWatch As ExchangeCommandPermissionWatch
    Public ReadOnly Property LocalCatalog As ISharePeerCopyLocalRootCatalog
    Public ReadOnly Property PeerDirectory As SharePeerCopyPeerDirectoryContext

    Friend Sub New(controllerId As String,
                   requestId As String,
                   stillPermitted As Func(Of Boolean),
                   permissionWatch As ExchangeCommandPermissionWatch,
                   localCatalog As ISharePeerCopyLocalRootCatalog,
                   peerDirectory As SharePeerCopyPeerDirectoryContext)
        Me.ControllerId = If(controllerId, String.Empty)
        Me.RequestId = If(requestId, String.Empty)
        Me.StillPermitted = stillPermitted
        Me.PermissionWatch = permissionWatch
        Me.LocalCatalog = localCatalog
        Me.PeerDirectory = peerDirectory
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SharePeerCopyStartContext)
    End Function

End Class

''' <summary>Bounded async peer-copy job coordinator.</summary>
Friend NotInheritable Class SharePeerCopyJobs
    Implements IDisposable

    Private Const SafeDataJsonMaxBytes As Integer = 64512
    Private Const Rfc3339Format As String = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'"
    Private Const RemoteCommitLockName As String = ".fms-peercopy-commit.lock"
    Private Const MaxRemoteCommitAttempts As Integer = 64
    Private Const MaxRemoteLockAttempts As Integer = 20
    Private Const RemoteLockRetryDelayMs As Integer = 50
    Private Const KeptPartCleanupMs As Integer = 500

    Private Shared ReadOnly RemoteDirLocks As New ConcurrentDictionary(Of String, SemaphoreSlim)(StringComparer.OrdinalIgnoreCase)

    Private NotInheritable Class SessionSlot
        Public Current As ISharePeerCopySftpSession

        Friend Sub New(initial As ISharePeerCopySftpSession)
            Me.Current = initial
        End Sub
    End Class

    ''' <summary>Size and time of the source file the current <c>.part</c> was started from.</summary>
    Private NotInheritable Class SourceVersion
        Public Size As Long
        Public LastWriteUtc As Nullable(Of DateTime)

        Friend Sub New(size As Long, lastWriteUtc As Nullable(Of DateTime))
            Me.Size = size
            Me.LastWriteUtc = lastWriteUtc
        End Sub
    End Class

    Private NotInheritable Class PlannedSubDirectory
        Public ReadOnly RelativePosix As String
        Public ReadOnly DisplayPath As String
        Public ReadOnly SourceLastWriteUtc As Nullable(Of DateTime)

        Friend Sub New(relativePosix As String,
                       displayPath As String,
                       Optional sourceLastWriteUtc As Nullable(Of DateTime) = Nothing)
            Me.RelativePosix = relativePosix
            Me.DisplayPath = displayPath
            Me.SourceLastWriteUtc = sourceLastWriteUtc
        End Sub
    End Class

    Private NotInheritable Class PlannedPullFile
        Public ReadOnly RemotePath As String
        Public ReadOnly RelativeSubDirPosix As String
        Public ReadOnly FileName As String
        Public ReadOnly RelativeDisplayPath As String
        Public ReadOnly ExpectedSize As Long
        Public ReadOnly SourceLastWriteUtc As Nullable(Of DateTime)

        Friend Sub New(remotePath As String,
                       relativeSubDirPosix As String,
                       fileName As String,
                       relativeDisplayPath As String,
                       expectedSize As Long,
                       sourceLastWriteUtc As Nullable(Of DateTime))
            Me.RemotePath = remotePath
            Me.RelativeSubDirPosix = relativeSubDirPosix
            Me.FileName = fileName
            Me.RelativeDisplayPath = relativeDisplayPath
            Me.ExpectedSize = expectedSize
            Me.SourceLastWriteUtc = sourceLastWriteUtc
        End Sub
    End Class

    Private NotInheritable Class PlannedPullItem
        Public ReadOnly TopItem As String
        Public ReadOnly IsDirectory As Boolean
        Public ReadOnly SourceLastWriteUtc As Nullable(Of DateTime)
        Public ReadOnly SubDirectories As New List(Of PlannedSubDirectory)()
        Public ReadOnly Files As New List(Of PlannedPullFile)()
        Public HadFailure As Boolean

        Friend Sub New(topItem As String,
                       isDirectory As Boolean,
                       Optional sourceLastWriteUtc As Nullable(Of DateTime) = Nothing)
            Me.TopItem = topItem
            Me.IsDirectory = isDirectory
            Me.SourceLastWriteUtc = sourceLastWriteUtc
        End Sub
    End Class

    Private NotInheritable Class PlannedPushFile
        Public ReadOnly LocalPath As String
        Public ReadOnly RelativeSubDirPosix As String
        Public ReadOnly FileName As String
        Public ReadOnly RelativeDisplayPath As String
        Public ReadOnly ExpectedSize As Long
        Public ReadOnly SourceLastWriteUtc As DateTime

        Friend Sub New(localPath As String,
                       relativeSubDirPosix As String,
                       fileName As String,
                       relativeDisplayPath As String,
                       expectedSize As Long,
                       sourceLastWriteUtc As DateTime)
            Me.LocalPath = localPath
            Me.RelativeSubDirPosix = relativeSubDirPosix
            Me.FileName = fileName
            Me.RelativeDisplayPath = relativeDisplayPath
            Me.ExpectedSize = expectedSize
            Me.SourceLastWriteUtc = sourceLastWriteUtc
        End Sub
    End Class

    Private NotInheritable Class PlannedPushItem
        Public ReadOnly TopItem As String
        Public ReadOnly IsDirectory As Boolean
        Public ReadOnly SourceLastWriteUtc As Nullable(Of DateTime)
        Public ReadOnly SubDirectories As New List(Of PlannedSubDirectory)()
        Public ReadOnly Files As New List(Of PlannedPushFile)()
        Public HadFailure As Boolean

        Friend Sub New(topItem As String,
                       isDirectory As Boolean,
                       Optional sourceLastWriteUtc As Nullable(Of DateTime) = Nothing)
            Me.TopItem = topItem
            Me.IsDirectory = isDirectory
            Me.SourceLastWriteUtc = sourceLastWriteUtc
        End Sub
    End Class

    ''' <summary>A file a lane is transferring now; <see cref="BytesDone"/> is guarded by the job's gate.</summary>
    Private NotInheritable Class InFlightFile
        Public ReadOnly Path As String
        ''' <summary>Changes only when the source changed during a reconnect; guarded by the job's gate.</summary>
        Public BytesTotal As Long
        Public BytesDone As Long

        Friend Sub New(path As String, bytesTotal As Long)
            Me.Path = path
            Me.BytesTotal = Math.Max(0L, bytesTotal)
        End Sub
    End Class

    Private NotInheritable Class JobRecord
        Public ReadOnly JobId As String
        Public ReadOnly ControllerId As String
        Public ReadOnly StartRequestId As String
        Public ReadOnly Direction As String
        Public ReadOnly LocalResourceId As String
        Public ReadOnly LocalRootCanonical As String
        Public ReadOnly LocalBasePathCanonical As String
        Public ReadOnly RemoteBasePath As String
        Public ReadOnly Items As IReadOnlyList(Of String)
        Public ReadOnly LocalCatalog As ISharePeerCopyLocalRootCatalog
        Public ReadOnly PeerHostKeyFingerprint As String
        Public ReadOnly Parts As New SharePeerCopyPartTracker()
        Public ReadOnly Pool As SharePeerCopySessionPool
        Public ReadOnly Cts As New CancellationTokenSource()
        Public ReadOnly DoneTcs As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Public ReadOnly Gate As New Object()
        Public ReadOnly CompletedItems As New List(Of RemoteControlPeerCopyCompletedItem)()
        Public ReadOnly Failures As New List(Of RemoteControlPeerCopyFailure)()

        Public State As RemoteControlPeerCopyState = RemoteControlPeerCopyState.Running
        Public FilesDone As Long
        Public FilesTotal As Long
        Public BytesDone As Long
        Public BytesTotal As Long
        Public CurrentFile As String = String.Empty
        ''' <summary>One entry per lane that is transferring a file, in start order; guarded by <see cref="Gate"/>.</summary>
        Public ReadOnly InFlight As New List(Of InFlightFile)()
        Public DateNotKeptCount As Long
        Public Reason As String = String.Empty
        Public AbortReason As String = String.Empty
        Public UpdatedAtUtc As DateTimeOffset
        Public DoneAtUtc As Nullable(Of DateTimeOffset)
        Public LastControllerActivityUtc As DateTimeOffset
        Public PermissionRegistration As CancellationTokenRegistration
        Public PermissionWatch As ExchangeCommandPermissionWatch
        Public WorkerTask As Task

        Friend Sub New(args As SharePeerCopyStartArgs,
                       controllerId As String,
                       requestId As String,
                       localResourceId As String,
                       localRootCanonical As String,
                       localBasePathCanonical As String,
                       remoteBasePath As String,
                       localCatalog As ISharePeerCopyLocalRootCatalog,
                       peerHostKeyFingerprint As String,
                       pool As SharePeerCopySessionPool,
                       nowUtc As DateTimeOffset)
            Me.JobId = args.JobId
            Me.ControllerId = controllerId
            Me.StartRequestId = If(requestId, String.Empty)
            Me.Direction = args.Direction
            Me.LocalResourceId = localResourceId
            Me.LocalRootCanonical = localRootCanonical
            Me.LocalBasePathCanonical = localBasePathCanonical
            Me.RemoteBasePath = remoteBasePath
            Me.Items = args.Items
            Me.LocalCatalog = localCatalog
            Me.PeerHostKeyFingerprint = If(peerHostKeyFingerprint, String.Empty)
            Me.Pool = pool
            Me.UpdatedAtUtc = nowUtc
            Me.LastControllerActivityUtc = nowUtc
        End Sub

        Public ReadOnly Property Key As String
            Get
                Return MakeJobKey(ControllerId, JobId)
            End Get
        End Property
    End Class

    Private NotInheritable Class TerminalEntry
        Public ReadOnly Key As String
        Public ReadOnly Record As JobRecord
        Public ReadOnly TerminatedAtUtc As DateTimeOffset

        Friend Sub New(record As JobRecord, terminatedAtUtc As DateTimeOffset)
            Me.Key = record.Key
            Me.Record = record
            Me.TerminatedAtUtc = terminatedAtUtc
        End Sub
    End Class

    Private ReadOnly _options As SharePeerCopyJobsOptions
    Private ReadOnly _ringCapacity As Integer
    Private ReadOnly _gate As New Object()
    Private ReadOnly _activeJobs As New Dictionary(Of String, JobRecord)(StringComparer.Ordinal)
    Private ReadOnly _terminalRing As New LinkedList(Of TerminalEntry)()
    Private ReadOnly _terminalByKey As New Dictionary(Of String, LinkedListNode(Of TerminalEntry))(StringComparer.Ordinal)
    Private ReadOnly _sweepTimer As System.Threading.Timer
    Private _disposed As Integer

    Friend Sub New(Optional options As SharePeerCopyJobsOptions = Nothing)
        _options = If(options, New SharePeerCopyJobsOptions())
        _ringCapacity = Math.Max(RemoteControlPeerCopyLimits.MinTerminalRingEntries, _options.TerminalRingCapacity)
        If _options.EnableBackgroundSweep Then
            _sweepTimer = New System.Threading.Timer(
                Sub(state As Object) SweepIdleAndExpired(),
                Nothing,
                _options.SweepInterval,
                _options.SweepInterval)
        End If
    End Sub

    Friend ReadOnly Property ActiveJobCount As Integer
        Get
            SyncLock _gate
                Return _activeJobs.Count
            End SyncLock
        End Get
    End Property

    Friend ReadOnly Property TerminalEntryCount As Integer
        Get
            SyncLock _gate
                PruneTerminalRingLocked(_options.UtcNow.Invoke())
                Return _terminalRing.Count
            End SyncLock
        End Get
    End Property

    Friend Async Function HandleStartAsync(context As SharePeerCopyStartContext,
                                           argsJson As String,
                                           ct As CancellationToken) As Task(Of RemoteControlAnswer)
        If Volatile.Read(_disposed) <> 0 Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
        If context Is Nothing OrElse String.IsNullOrEmpty(context.ControllerId) Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If

        Dim parsed As SharePeerCopyValidationResult(Of SharePeerCopyStartArgs) =
            SharePeerCopyValidation.ParseStartArgs(argsJson, _options.AllowPush)
        If Not parsed.Ok Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Dim args As SharePeerCopyStartArgs = parsed.Value

        If Not CheckPermitted(context) Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
        End If

        Dim jobKey As String = MakeJobKey(context.ControllerId, args.JobId)
        SyncLock _gate
            Dim existing As JobRecord = Nothing
            If _activeJobs.TryGetValue(jobKey, existing) Then
                If context.RequestId.Length > 0 AndAlso String.Equals(existing.StartRequestId, context.RequestId, StringComparison.Ordinal) Then
                    Return BuildAcceptedAnswer(existing.JobId, existing.Direction)
                End If
                Return RefusedAnswer(RemoteControlRefusal.Busy.Token, "Job already active.")
            End If
            If _activeJobs.Count >= _options.MaxConcurrentJobs Then
                Return RefusedAnswer(RemoteControlRefusal.Busy.Token, "Maximum concurrent peer-copy jobs reached.")
            End If
        End SyncLock

        ' Pre-admission probe (NO slot consumed yet).
        Dim isPull As Boolean = String.Equals(args.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
        Dim localResourceId As String = If(isPull, args.DestinationResourceId, args.SourceResourceId)
        Dim peerResourceId As String = If(isPull, args.SourceResourceId, args.DestinationResourceId)
        Dim localRole As SharePeerCopyLocalRole = If(isPull, SharePeerCopyLocalRole.Destination, SharePeerCopyLocalRole.Source)
        Dim localRelPath As String = If(isPull, args.DestinationPath, args.SourcePath)
        Dim peerRelPath As String = If(isPull, args.SourcePath, args.DestinationPath)

        Dim localRootResult As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveRoot(context.LocalCatalog, localResourceId, localRole)
        If Not localRootResult.Ok Then
            Return AnswerForReason(localRootResult.Reason)
        End If
        Dim localRootCanonical As String = localRootResult.Value

        Dim localBaseResult As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveConfinedPath(
            localRootCanonical, localRelPath, localRole, mustExist:=Not isPull, catalog:=context.LocalCatalog)
        If Not localBaseResult.Ok Then
            Return AnswerForReason(localBaseResult.Reason)
        End If
        Dim localBaseCanonical As String = localBaseResult.Value

        Dim peerResult As SharePeerCopyPeerResolveResult = SharePeerCopyPeerResolver.Resolve(context.PeerDirectory, peerResourceId)
        If Not peerResult.Ok Then
            Return AnswerForReason(peerResult.Reason)
        End If
        Dim peer As SharePeerCopyResolvedPeer = peerResult.Peer

        Dim connectTimeout As TimeSpan = TimeSpan.FromSeconds(args.ConnectTimeoutSeconds)
        Dim pinStore As ISharePeerCopyPinStore = If(context.PeerDirectory Is Nothing, Nothing, context.PeerDirectory.PinStore)
        Dim dialResult As SharePeerCopyDialResult = Nothing
        Try
            dialResult = Await _options.Dialer.DialDirectAsync(peer, connectTimeout, pinStore, ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            Return RemoteControlAnswer.Failed(RemoteControlPeerCopyReasons.DirectUnreachable, "Direct probe cancelled.", 1)
        End Try
        If dialResult Is Nothing OrElse Not dialResult.Ok OrElse dialResult.Session Is Nothing Then
            Dim dialReason As String = If(dialResult Is Nothing OrElse dialResult.Reason.Length = 0,
                                          RemoteControlPeerCopyReasons.DirectUnreachable,
                                          dialResult.Reason)
            Return AnswerForReason(dialReason)
        End If

        Dim probedSession As ISharePeerCopySftpSession = dialResult.Session
        Dim remoteBasePath As String = JoinRemotePath(probedSession.RemoteRoot, peerRelPath)
        Try
            If isPull AndAlso peerRelPath.Length > 0 Then
                Dim baseStat As SharePeerCopyRemoteEntry = Await probedSession.StatAsync(remoteBasePath, ct).ConfigureAwait(False)
                If baseStat Is Nothing OrElse Not baseStat.IsDirectory OrElse baseStat.IsSymbolicLink Then
                    probedSession.Dispose()
                    Return AnswerForReason(If(baseStat IsNot Nothing AndAlso baseStat.IsSymbolicLink,
                                              RemoteControlPeerCopyReasons.SourceDenied,
                                              RemoteControlPeerCopyReasons.SourceNotFound))
                End If
            ElseIf Not isPull AndAlso peerRelPath.Length > 0 Then
                Dim baseStat As SharePeerCopyRemoteEntry = Await probedSession.StatAsync(remoteBasePath, ct).ConfigureAwait(False)
                If baseStat IsNot Nothing AndAlso (Not baseStat.IsDirectory OrElse baseStat.IsSymbolicLink) Then
                    probedSession.Dispose()
                    Return AnswerForReason(RemoteControlPeerCopyReasons.DestinationDenied)
                End If
            End If
        Catch ex As SharePeerCopyTransferException
            probedSession.Dispose()
            Return AnswerForReason(If(isPull, ex.Reason, RemapPushRemoteReason(ex.Reason)))
        Catch ex As Exception
            probedSession.Dispose()
            Return AnswerForReason(RemoteControlPeerCopyReasons.DirectUnreachable)
        End Try

        ' Atomic admission under lock.
        If Not CheckPermitted(context) Then
            probedSession.Dispose()
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
        End If

        Dim nowUtc As DateTimeOffset = _options.UtcNow.Invoke()
        Dim pool As New SharePeerCopySessionPool(peer, _options.Dialer, pinStore, connectTimeout, probedSession, _options.MaxWorkerLanesPerJob)
        Dim job As New JobRecord(args, context.ControllerId, context.RequestId, localResourceId,
                                 localRootCanonical, localBaseCanonical, remoteBasePath,
                                 context.LocalCatalog, peer.HostKeyFingerprint, pool, nowUtc)

        SyncLock _gate
            If Volatile.Read(_disposed) <> 0 Then
                pool.Dispose()
                Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
            End If
            Dim existing As JobRecord = Nothing
            If _activeJobs.TryGetValue(jobKey, existing) Then
                pool.Dispose()
                If context.RequestId.Length > 0 AndAlso String.Equals(existing.StartRequestId, context.RequestId, StringComparison.Ordinal) Then
                    Return BuildAcceptedAnswer(existing.JobId, existing.Direction)
                End If
                Return RefusedAnswer(RemoteControlRefusal.Busy.Token, "Job already active.")
            End If
            If _activeJobs.Count >= _options.MaxConcurrentJobs Then
                pool.Dispose()
                Return RefusedAnswer(RemoteControlRefusal.Busy.Token, "Maximum concurrent peer-copy jobs reached.")
            End If
            _activeJobs(jobKey) = job
        End SyncLock

        ' Attach live permission watch callback for immediate mid-job revocation abort.
        If context.PermissionWatch IsNot Nothing Then
            job.PermissionWatch = context.PermissionWatch
            job.PermissionRegistration = context.PermissionWatch.Token.Register(
                Sub() TriggerAbort(job, RemoteControlRefusal.NotPermitted.Token))
        End If

        Dim localCatalog As ISharePeerCopyLocalRootCatalog = context.LocalCatalog
        Dim stillPermitted As Func(Of Boolean) = context.StillPermitted
        job.WorkerTask = Task.Run(Function() RunJobAsync(job, localCatalog, stillPermitted))

        Return BuildAcceptedAnswer(job.JobId, job.Direction)
    End Function

    Friend Function HandleStatus(controllerId As String, argsJson As String) As RemoteControlAnswer
        If String.IsNullOrEmpty(controllerId) Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Dim parsed As SharePeerCopyValidationResult(Of SharePeerCopyStatusArgs) =
            SharePeerCopyValidation.ParseStatusArgs(argsJson)
        If Not parsed.Ok Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Dim args As SharePeerCopyStatusArgs = parsed.Value
        Dim job As JobRecord = FindOwnedJob(controllerId, args.JobId)
        If job Is Nothing Then
            Return RefusedAnswer(RemoteControlPeerCopyReasons.NotFound, "Job not found.")
        End If

        Dim nowUtc As DateTimeOffset = _options.UtcNow.Invoke()
        Dim state As RemoteControlPeerCopyState
        Dim direction As String
        Dim filesDone As Long
        Dim filesTotal As Long
        Dim bytesDone As Long
        Dim bytesTotal As Long
        Dim currentFile As String
        Dim currentFiles As RemoteControlPeerCopyCurrentFile()
        Dim reason As String
        Dim updatedAt As String
        Dim doneAt As String
        Dim allCompleted As RemoteControlPeerCopyCompletedItem()
        Dim allFailures As RemoteControlPeerCopyFailure()

        SyncLock job.Gate
            If job.State = RemoteControlPeerCopyState.Running Then
                job.LastControllerActivityUtc = nowUtc
            End If
            state = job.State
            direction = job.Direction
            filesDone = job.FilesDone
            filesTotal = job.FilesTotal
            bytesDone = job.BytesDone
            bytesTotal = job.BytesTotal
            currentFile = job.CurrentFile
            currentFiles = job.InFlight.Select(
                Function(f) New RemoteControlPeerCopyCurrentFile(f.Path, Math.Min(f.BytesDone, f.BytesTotal), f.BytesTotal)).ToArray()
            reason = job.Reason
            updatedAt = FormatUtc(job.UpdatedAtUtc)
            doneAt = If(job.DoneAtUtc.HasValue, FormatUtc(job.DoneAtUtc.Value), String.Empty)
            allCompleted = job.CompletedItems.ToArray()
            allFailures = job.Failures.ToArray()
        End SyncLock

        Dim itemStart As Integer = Math.Min(args.ItemOffset, allCompleted.Length)
        Dim itemCount As Integer = Math.Min(args.ItemLimit, allCompleted.Length - itemStart)
        Dim failStart As Integer = Math.Min(args.FailureOffset, allFailures.Length)
        Dim failCount As Integer = Math.Min(args.FailureLimit, allFailures.Length - failStart)

        ' Guarantee serialized payload stays strictly <= 65536 bytes (even with requestId echoed).
        Dim dataJson As String = String.Empty
        While True
            Dim moreCompleted As Boolean = (itemStart + itemCount) < allCompleted.Length
            Dim moreFailures As Boolean = (failStart + failCount) < allFailures.Length
            dataJson = SerializeStatusData(
                args.JobId,
                RemoteControlPeerCopyStates.Token(state),
                direction,
                filesDone,
                filesTotal,
                bytesDone,
                bytesTotal,
                currentFile,
                currentFiles,
                allCompleted.Length,
                allFailures.Length,
                allCompleted,
                itemStart,
                itemCount,
                moreCompleted,
                allFailures,
                failStart,
                failCount,
                moreFailures,
                reason,
                updatedAt,
                doneAt)
            If Encoding.UTF8.GetByteCount(dataJson) <= SafeDataJsonMaxBytes Then
                Return RemoteControlAnswer.Done(dataJson)
            End If
            If itemCount = 0 AndAlso failCount = 0 Then
                ' Drop currentFiles and currentFile if the static envelope alone somehow exceeded budget.
                currentFile = String.Empty
                currentFiles = Nothing
                dataJson = SerializeStatusData(
                    args.JobId, RemoteControlPeerCopyStates.Token(state), direction,
                    filesDone, filesTotal, bytesDone, bytesTotal, currentFile, currentFiles,
                    allCompleted.Length, allFailures.Length,
                    allCompleted, itemStart, 0, itemStart < allCompleted.Length,
                    allFailures, failStart, 0, failStart < allFailures.Length,
                    reason, updatedAt, doneAt)
                Return RemoteControlAnswer.Done(dataJson)
            End If
            If itemCount >= failCount AndAlso itemCount > 0 Then
                itemCount = Math.Max(0, itemCount \ 2)
            ElseIf failCount > 0 Then
                failCount = Math.Max(0, failCount \ 2)
            End If
        End While
        Return RemoteControlAnswer.Done(dataJson)
    End Function

    Friend Async Function HandleCancelAsync(controllerId As String,
                                            argsJson As String,
                                            Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlAnswer)
        If String.IsNullOrEmpty(controllerId) Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Dim parsed As SharePeerCopyValidationResult(Of SharePeerCopyCancelArgs) =
            SharePeerCopyValidation.ParseCancelArgs(argsJson)
        If Not parsed.Ok Then
            Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
        End If
        Dim jobId As String = parsed.Value.JobId
        Dim jobKey As String = MakeJobKey(controllerId, jobId)

        Dim job As JobRecord = Nothing
        SyncLock _gate
            If Not _activeJobs.TryGetValue(jobKey, job) Then
                Return BuildCancelAnswer(jobId, cancelled:=False)
            End If
        End SyncLock

        Dim cancelled As Boolean = False
        SyncLock job.Gate
            If job.State = RemoteControlPeerCopyState.Running Then
                job.LastControllerActivityUtc = _options.UtcNow.Invoke()
                If job.AbortReason.Length = 0 Then job.AbortReason = String.Empty
                cancelled = True
            End If
        End SyncLock

        If Not cancelled Then Return BuildCancelAnswer(jobId, cancelled:=False)

        TriggerAbort(job, String.Empty)

        ' Wait briefly for worker cleanup (deleting .part residue and releasing ALL SFTP sessions).
        Dim completed As Boolean = False
        Try
            Using waitCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                waitCts.CancelAfter(_options.CancelWaitTimeout)
                Await job.DoneTcs.Task.WaitAsync(waitCts.Token).ConfigureAwait(False)
                completed = True
            End Using
        Catch ex As OperationCanceledException
        End Try

        If Not completed Then
            job.Pool.AbortAll()
            job.Parts.CleanupAll()
            Try
                Using finalWaitCts As New CancellationTokenSource(TimeSpan.FromMilliseconds(500))
                    Await job.DoneTcs.Task.WaitAsync(finalWaitCts.Token).ConfigureAwait(False)
                End Using
            Catch ex As OperationCanceledException
            End Try
        End If

        Return BuildCancelAnswer(jobId, cancelled:=True)
    End Function

    ''' <summary>Re-checks local root usability (shared, writable, PIN, cloud, canonical path unchanged) across all active jobs.</summary>
    Friend Sub RevalidateActiveJobs()
        Dim snapshot As List(Of JobRecord)
        SyncLock _gate
            snapshot = _activeJobs.Values.ToList()
        End SyncLock
        For Each job As JobRecord In snapshot
            Dim reason As String = ValidateLocalRootStillUsable(job, job.LocalCatalog)
            If Not String.IsNullOrEmpty(reason) Then
                TriggerAbort(job, reason)
            End If
        Next
    End Sub

    ''' <summary>Immediately aborts any active job whose local root matches <paramref name="resourceId"/>.</summary>
    Friend Sub NotifyLocalRootUnshared(resourceId As String)
        If String.IsNullOrEmpty(resourceId) Then Return
        Dim toAbort As List(Of JobRecord)
        SyncLock _gate
            toAbort = _activeJobs.Values.
                Where(Function(j) String.Equals(j.LocalResourceId, resourceId, StringComparison.Ordinal)).
                ToList()
        End SyncLock
        For Each job As JobRecord In toAbort
            Dim reason As String = If(String.Equals(job.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal),
                                      RemoteControlPeerCopyReasons.DestinationDenied,
                                      RemoteControlPeerCopyReasons.SourceDenied)
            TriggerAbort(job, reason)
        Next
    End Sub

    ''' <summary>Immediately aborts active jobs whose local root is no longer in <paramref name="activeResourceIds"/>.</summary>
    Friend Sub NotifyLocalRootsChanged(activeResourceIds As IEnumerable(Of String))
        Dim active As New HashSet(Of String)(If(activeResourceIds, Array.Empty(Of String)()), StringComparer.Ordinal)
        Dim toAbort As List(Of JobRecord)
        SyncLock _gate
            toAbort = _activeJobs.Values.
                Where(Function(j) Not active.Contains(j.LocalResourceId)).
                ToList()
        End SyncLock
        For Each job As JobRecord In toAbort
            Dim reason As String = If(String.Equals(job.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal),
                                      RemoteControlPeerCopyReasons.DestinationDenied,
                                      RemoteControlPeerCopyReasons.SourceDenied)
            TriggerAbort(job, reason)
        Next
    End Sub

    ''' <summary>Aborts active jobs idle beyond <see cref="SharePeerCopyJobsOptions.IdleTimeout"/> and prunes expired terminal entries.</summary>
    Friend Sub SweepIdleAndExpired()
        Dim nowUtc As DateTimeOffset = _options.UtcNow.Invoke()
        Dim idleJobs As New List(Of JobRecord)()
        SyncLock _gate
            PruneTerminalRingLocked(nowUtc)
            For Each job As JobRecord In _activeJobs.Values
                SyncLock job.Gate
                    If job.State = RemoteControlPeerCopyState.Running AndAlso
                       (nowUtc - job.LastControllerActivityUtc) >= _options.IdleTimeout Then
                        idleJobs.Add(job)
                    End If
                End SyncLock
            Next
        End SyncLock
        For Each job As JobRecord In idleJobs
            TriggerAbort(job, RemoteControlPeerCopyReasons.ControllerTimeout)
        Next
    End Sub

    ''' <summary>Test seam: awaits terminal state of an active or terminal job without polling sleeps.</summary>
    Friend Async Function WaitForJobAsync(controllerId As String,
                                          jobId As String,
                                          ct As CancellationToken) As Task
        Dim job As JobRecord = FindOwnedJob(controllerId, jobId)
        If job Is Nothing Then Return
        Await job.DoneTcs.Task.WaitAsync(ct).ConfigureAwait(False)
    End Function

    ''' <summary>Test seam: returns the count of pushed files whose modified time was not preserved on read-back.</summary>
    Friend Function GetDateNotKeptCount(controllerId As String, jobId As String) As Long
        Dim job As JobRecord = FindOwnedJob(controllerId, jobId)
        If job Is Nothing Then Return 0L
        SyncLock job.Gate
            Return job.DateNotKeptCount
        End SyncLock
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
        _sweepTimer?.Dispose()
        Dim active As List(Of JobRecord)
        SyncLock _gate
            active = _activeJobs.Values.ToList()
        End SyncLock
        For Each job As JobRecord In active
            TriggerAbort(job, RemoteControlRefusal.NotPermitted.Token)
        Next
    End Sub

    ' ---- transfer execution ---------------------------------------------------------------------------------------

    Private Async Function RunJobAsync(job As JobRecord,
                                       localCatalog As ISharePeerCopyLocalRootCatalog,
                                       stillPermitted As Func(Of Boolean)) As Task
        Dim ct As CancellationToken = job.Cts.Token
        Dim finalState As RemoteControlPeerCopyState = RemoteControlPeerCopyState.Done
        Dim finalReason As String = String.Empty
        Dim slot As New SessionSlot(job.Pool.InitialSession())

        Try
            If String.Equals(job.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal) Then
                Await ExecutePullAsync(job, slot, localCatalog, stillPermitted, ct).ConfigureAwait(False)
            Else
                Await ExecutePushAsync(job, slot, localCatalog, stillPermitted, ct).ConfigureAwait(False)
            End If

            SyncLock job.Gate
                If job.Failures.Count > 0 AndAlso job.FilesDone > 0 Then
                    finalState = RemoteControlPeerCopyState.[Partial]
                    finalReason = job.Failures(0).Reason
                ElseIf job.Failures.Count > 0 Then
                    finalState = RemoteControlPeerCopyState.Failed
                    finalReason = job.Failures(0).Reason
                Else
                    finalState = RemoteControlPeerCopyState.Done
                    finalReason = String.Empty
                End If
            End SyncLock
        Catch ex As Exception When ct.IsCancellationRequested
            finalState = RemoteControlPeerCopyState.Cancelled
            SyncLock job.Gate
                finalReason = job.AbortReason
            End SyncLock
        Catch ex As OperationCanceledException
            finalState = RemoteControlPeerCopyState.Cancelled
            SyncLock job.Gate
                finalReason = job.AbortReason
            End SyncLock
        Catch ex As SharePeerCopyTransferException
            finalState = If(GetFilesDone(job) > 0, RemoteControlPeerCopyState.[Partial], RemoteControlPeerCopyState.Failed)
            finalReason = ex.Reason
        Catch ex As Exception
            finalState = If(GetFilesDone(job) > 0, RemoteControlPeerCopyState.[Partial], RemoteControlPeerCopyState.Failed)
            finalReason = RemoteControlPeerCopyReasons.CopyFailed
        Finally
            ' Always clean incomplete .part residue, release ALL SFTP sessions, and detach permission watch.
            job.Parts.CleanupAll()
            job.Pool.ReleaseAll()
            job.PermissionRegistration.Dispose()
            job.PermissionWatch?.Dispose()

            Dim nowUtc As DateTimeOffset = _options.UtcNow.Invoke()
            SyncLock job.Gate
                job.State = finalState
                job.Reason = finalReason
                job.CurrentFile = String.Empty
                job.InFlight.Clear()
                job.UpdatedAtUtc = nowUtc
                job.DoneAtUtc = nowUtc
            End SyncLock

            SyncLock _gate
                _activeJobs.Remove(job.Key)
                Dim existingNode As LinkedListNode(Of TerminalEntry) = Nothing
                If _terminalByKey.TryGetValue(job.Key, existingNode) Then
                    _terminalRing.Remove(existingNode)
                    _terminalByKey.Remove(job.Key)
                End If
                Dim node As LinkedListNode(Of TerminalEntry) = _terminalRing.AddLast(New TerminalEntry(job, nowUtc))
                _terminalByKey(job.Key) = node
                PruneTerminalRingLocked(nowUtc)
            End SyncLock

            job.Cts.Dispose()
            job.DoneTcs.TrySetResult(True)
        End Try
    End Function

    Private Async Function OpenWorkerLanesAsync(job As JobRecord,
                                                initialSlot As SessionSlot,
                                                totalFiles As Integer,
                                                ct As CancellationToken) As Task(Of List(Of SessionSlot))
        Dim lanes As New List(Of SessionSlot) From {initialSlot}
        Dim targetLanes As Integer = Math.Min(job.Pool.MaxLanes, totalFiles)
        While lanes.Count < targetLanes
            ct.ThrowIfCancellationRequested()
            Dim extra As ISharePeerCopySftpSession = Await job.Pool.TryOpenAdditionalLaneAsync(ct).ConfigureAwait(False)
            If extra Is Nothing Then Exit While
            lanes.Add(New SessionSlot(extra))
        End While
        Return lanes
    End Function

    Private Shared Async Function RunWorkOnLanesAsync(Of TWork)(
        lanes As List(Of SessionSlot),
        items As IReadOnlyList(Of TWork),
        workAsync As Func(Of SessionSlot, TWork, CancellationToken, Task),
        jobCt As CancellationToken) As Task

        If items Is Nothing OrElse items.Count = 0 Then Return
        Dim workerCount As Integer = Math.Min(lanes.Count, items.Count)
        If workerCount <= 1 Then
            Dim singleSlot As SessionSlot = lanes(0)
            For Each item As TWork In items
                jobCt.ThrowIfCancellationRequested()
                Await workAsync.Invoke(singleSlot, item, jobCt).ConfigureAwait(False)
            Next
            Return
        End If

        Dim queue As New ConcurrentQueue(Of TWork)(items)
        Dim firstFatal As SharePeerCopyTransferException = Nothing
        Dim firstUnexpected As Exception = Nothing

        Using workerCts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(jobCt)
            Dim tasks As New List(Of Task)(workerCount)
            For i As Integer = 0 To workerCount - 1
                Dim laneSlot As SessionSlot = lanes(i)
                tasks.Add(Task.Run(
                    Async Function()
                        Dim workItem As TWork = Nothing
                        While Not workerCts.IsCancellationRequested AndAlso queue.TryDequeue(workItem)
                            Try
                                Await workAsync.Invoke(laneSlot, workItem, workerCts.Token).ConfigureAwait(False)
                            Catch ex As OperationCanceledException
                                Exit While
                            Catch ex As SharePeerCopyTransferException
                                If Interlocked.CompareExchange(firstFatal, ex, Nothing) Is Nothing Then
                                    Try
                                        workerCts.Cancel()
                                    Catch
                                    End Try
                                End If
                                Exit While
                            Catch ex As Exception
                                If Interlocked.CompareExchange(firstUnexpected, ex, Nothing) Is Nothing Then
                                    Try
                                        workerCts.Cancel()
                                    Catch
                                    End Try
                                End If
                                Exit While
                            End Try
                        End While
                    End Function))
            Next
            Await Task.WhenAll(tasks).ConfigureAwait(False)
        End Using

        jobCt.ThrowIfCancellationRequested()
        If firstFatal IsNot Nothing Then Throw firstFatal
        If firstUnexpected IsNot Nothing Then
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(firstUnexpected).Throw()
        End If
    End Function

    Private Async Function ExecutePullAsync(job As JobRecord,
                                              slot As SessionSlot,
                                              localCatalog As ISharePeerCopyLocalRootCatalog,
                                              stillPermitted As Func(Of Boolean),
                                              ct As CancellationToken) As Task
        ' Phase 1: pre-walk all requested items to populate exact totals before any transfer or destination write.
        Dim plannedItems As List(Of PlannedPullItem) =
            Await PreWalkPullItemsAsync(job, slot, localCatalog, stillPermitted, ct).ConfigureAwait(False)

        ' Phase 2: open up to MaxWorkerLanesPerJob lanes and transfer pre-walked files without modifying totals.
        Dim totalPlannedFiles As Integer = plannedItems.Sum(Function(p) p.Files.Count)
        Dim lanes As List(Of SessionSlot) = Await OpenWorkerLanesAsync(job, slot, totalPlannedFiles, ct).ConfigureAwait(False)

        Dim idx As Integer = 0
        While idx < plannedItems.Count
            EnsureCanContinue(job, localCatalog, stillPermitted, ct)

            If Not plannedItems(idx).IsDirectory Then
                Dim standaloneBatch As New List(Of PlannedPullItem)()
                While idx < plannedItems.Count AndAlso Not plannedItems(idx).IsDirectory
                    standaloneBatch.Add(plannedItems(idx))
                    idx += 1
                End While
                Await RunWorkOnLanesAsync(
                    lanes,
                    standaloneBatch,
                    Async Function(laneSlot As SessionSlot, planItem As PlannedPullItem, token As CancellationToken)
                        EnsureCanContinue(job, localCatalog, stillPermitted, token)
                        Dim singleFile As PlannedPullFile = planItem.Files(0)
                        Dim fileResult As SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo) =
                            Await PullSingleFileAsync(job, laneSlot, singleFile.RemotePath, singleFile.ExpectedSize,
                                                      job.LocalBasePathCanonical, singleFile.FileName,
                                                      localCatalog, stillPermitted, token,
                                                      singleFile.SourceLastWriteUtc, singleFile.RelativeDisplayPath).ConfigureAwait(False)
                        If fileResult.Ok Then
                            AddCompleted(job, New RemoteControlPeerCopyCompletedItem(planItem.TopItem, fileResult.Value.FinalName, 1, fileResult.Value.BytesWritten, True))
                        Else
                            AddFailure(job, planItem.TopItem, planItem.TopItem, fileResult.Reason)
                            If IsFatalTransferReason(fileResult.Reason) Then
                                Throw New SharePeerCopyTransferException(fileResult.Reason)
                            End If
                        End If
                    End Function,
                    ct).ConfigureAwait(False)
                Continue While
            End If

            Dim folderPlan As PlannedPullItem = plannedItems(idx)
            idx += 1

            ' Folder item: allocate non-overwriting top-level folder and copy all pre-walked nested files.
            Dim folderAlloc As SharePeerCopyLocalResult(Of String) = SharePeerCopyAtomicWriter.AllocateDestinationFolder(
                _options.Confinement, job.LocalRootCanonical, job.LocalBasePathCanonical, folderPlan.TopItem, localCatalog)
            If Not folderAlloc.Ok Then
                AddFailure(job, folderPlan.TopItem, folderPlan.TopItem, folderAlloc.Reason)
                If IsFatalTransferReason(folderAlloc.Reason) Then
                    Throw New SharePeerCopyTransferException(folderAlloc.Reason)
                End If
                Continue While
            End If

            Dim targetTopName As String = folderAlloc.Value
            Dim targetTopDir As String = Path.Combine(job.LocalBasePathCanonical, targetTopName)
            Dim itemFiles As Long = 0
            Dim itemBytes As Long = 0
            Dim itemHadFailure As Integer = If(folderPlan.HadFailure, 1, 0)

            Dim resolvedDirs As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {String.Empty, targetTopDir}
            }

            For Each subDir As PlannedSubDirectory In folderPlan.SubDirectories
                EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                Dim parentLocalDir As String = Nothing
                If Not resolvedDirs.TryGetValue(GetParentPosix(subDir.RelativePosix), parentLocalDir) Then
                    Continue For
                End If
                Dim candidateDir As String = Path.Combine(parentLocalDir, GetLeafPosix(subDir.RelativePosix))
                Dim subCheck As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveConfinedPath(
                    job.LocalRootCanonical,
                    SharePeerCopyAtomicWriter.MakeRelativePosix(job.LocalRootCanonical, candidateDir),
                    SharePeerCopyLocalRole.Destination, False, localCatalog)
                If Not subCheck.Ok Then
                    Volatile.Write(itemHadFailure, 1)
                    AddFailure(job, folderPlan.TopItem, subDir.DisplayPath, subCheck.Reason)
                    Continue For
                End If
                Try
                    Directory.CreateDirectory(subCheck.Value)
                Catch ex As UnauthorizedAccessException
                    Volatile.Write(itemHadFailure, 1)
                    AddFailure(job, folderPlan.TopItem, subDir.DisplayPath, RemoteControlPeerCopyReasons.DestinationDenied)
                    AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), False))
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.DestinationDenied)
                Catch ex As IOException
                    Dim dirReason As String = SharePeerCopyAtomicWriter.ClassifyIoFailure(ex)
                    Volatile.Write(itemHadFailure, 1)
                    AddFailure(job, folderPlan.TopItem, subDir.DisplayPath, dirReason)
                    If IsFatalTransferReason(dirReason) Then
                        AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), False))
                        Throw New SharePeerCopyTransferException(dirReason)
                    End If
                    Continue For
                End Try
                resolvedDirs(subDir.RelativePosix) = subCheck.Value
            Next

            Dim folderWork As New List(Of Tuple(Of PlannedPullFile, String))()
            For Each f As PlannedPullFile In folderPlan.Files
                Dim localTargetDir As String = Nothing
                If Not resolvedDirs.TryGetValue(f.RelativeSubDirPosix, localTargetDir) Then
                    Volatile.Write(itemHadFailure, 1)
                    Continue For
                End If
                folderWork.Add(Tuple.Create(f, localTargetDir))
            Next

            Try
                Await RunWorkOnLanesAsync(
                    lanes,
                    folderWork,
                    Async Function(laneSlot As SessionSlot, work As Tuple(Of PlannedPullFile, String), token As CancellationToken)
                        EnsureCanContinue(job, localCatalog, stillPermitted, token)
                        Dim f As PlannedPullFile = work.Item1
                        Dim localTargetDir As String = work.Item2
                        Dim fileResult As SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo) =
                            Await PullSingleFileAsync(job, laneSlot, f.RemotePath, f.ExpectedSize,
                                                      localTargetDir, f.FileName, localCatalog, stillPermitted, token,
                                                      f.SourceLastWriteUtc, f.RelativeDisplayPath).ConfigureAwait(False)
                        If fileResult.Ok Then
                            Interlocked.Increment(itemFiles)
                            Interlocked.Add(itemBytes, fileResult.Value.BytesWritten)
                        Else
                            Volatile.Write(itemHadFailure, 1)
                            AddFailure(job, folderPlan.TopItem, f.RelativeDisplayPath, fileResult.Reason)
                            If IsFatalTransferReason(fileResult.Reason) Then
                                Throw New SharePeerCopyTransferException(fileResult.Reason)
                            End If
                        End If
                    End Function,
                    ct).ConfigureAwait(False)
            Catch ex As SharePeerCopyTransferException
                ' Partial folder failure MUST mark top-level item verified: false.
                AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), False))
                Throw
            End Try

            ' Apply folder modified dates post-order (deepest child directories first, top-level folder last)
            ' after all nested files and subfolders are written (FMSWIN-1600).
            For subIdx As Integer = folderPlan.SubDirectories.Count - 1 To 0 Step -1
                Dim subDir As PlannedSubDirectory = folderPlan.SubDirectories(subIdx)
                Dim localSubDir As String = Nothing
                If resolvedDirs.TryGetValue(subDir.RelativePosix, localSubDir) Then
                    TryApplyLocalDirectoryLastWriteUtc(localSubDir, subDir.SourceLastWriteUtc)
                End If
            Next
            TryApplyLocalDirectoryLastWriteUtc(targetTopDir, folderPlan.SourceLastWriteUtc)

            ' Top-level folder is verified: true ONLY when every nested file completed and verified cleanly.
            AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), Volatile.Read(itemHadFailure) = 0))
        End While
    End Function

    Private Async Function PreWalkPullItemsAsync(job As JobRecord,
                                                 slot As SessionSlot,
                                                 localCatalog As ISharePeerCopyLocalRootCatalog,
                                                 stillPermitted As Func(Of Boolean),
                                                 ct As CancellationToken) As Task(Of List(Of PlannedPullItem))
        Dim plannedItems As New List(Of PlannedPullItem)()
        For Each topItem As String In job.Items
            EnsureCanContinue(job, localCatalog, stillPermitted, ct)
            Dim remoteItemPath As String = JoinRemotePath(job.RemoteBasePath, topItem)
            Dim stat As SharePeerCopyRemoteEntry = Await RunWithReconnectAsync(
                job, slot, Function(s, tok) s.StatAsync(remoteItemPath, tok), ct).ConfigureAwait(False)
            If stat Is Nothing Then
                AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceNotFound)
                Continue For
            End If
            If stat.IsSymbolicLink Then
                AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceDenied)
                Continue For
            End If
            If Not RemoteControlPeerCopyValidation.IsValidItemName(topItem) OrElse
               Not SharePeerCopyLocalConfinement.IsValidWindowsFileName(topItem) Then
                AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.DestinationDenied)
                Continue For
            End If

            If Not stat.IsDirectory Then
                Dim fileSize As Long = Math.Max(0L, stat.Size)
                AddTotals(job, 1, fileSize)
                Dim filePlan As New PlannedPullItem(topItem, isDirectory:=False)
                filePlan.Files.Add(New PlannedPullFile(remoteItemPath, String.Empty, topItem, topItem, fileSize, stat.LastWriteUtc))
                plannedItems.Add(filePlan)
                Continue For
            End If

            Dim planItem As New PlannedPullItem(topItem, isDirectory:=True, sourceLastWriteUtc:=stat.LastWriteUtc)
            Dim visitedRemoteDirs As New HashSet(Of String)(StringComparer.Ordinal) From {remoteItemPath}
            Dim walkQueue As New Queue(Of Tuple(Of String, String, String))()
            walkQueue.Enqueue(Tuple.Create(remoteItemPath, String.Empty, topItem))

            While walkQueue.Count > 0
                EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                Dim current As Tuple(Of String, String, String) = walkQueue.Dequeue()
                Dim entries As IReadOnlyList(Of SharePeerCopyRemoteEntry)
                Try
                    entries = Await RunWithReconnectAsync(
                        job, slot, Function(s, tok) s.ListDirectoryAsync(current.Item1, tok), ct).ConfigureAwait(False)
                Catch ex As SharePeerCopyTransferException
                    planItem.HadFailure = True
                    AddFailure(job, topItem, current.Item3, ex.Reason)
                    If IsFatalTransferReason(ex.Reason) Then Throw
                    Continue While
                End Try

                Dim dirFiles As Long = 0
                Dim dirBytes As Long = 0
                For Each entry As SharePeerCopyRemoteEntry In entries
                    EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                    Dim entryRel As String = current.Item3 & "/" & entry.Name
                    If Not RemoteControlPeerCopyValidation.IsValidItemName(entry.Name) OrElse
                       Not SharePeerCopyLocalConfinement.IsValidWindowsFileName(entry.Name) Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.DestinationDenied)
                        Continue For
                    End If
                    If entry.IsSymbolicLink Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                        Continue For
                    End If
                    If entry.IsDirectory Then
                        Dim childRemote As String = JoinRemotePath(current.Item1, entry.Name)
                        If Not visitedRemoteDirs.Add(childRemote) Then
                            planItem.HadFailure = True
                            AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                            Continue For
                        End If
                        Dim nextRelSubDir As String = CombinePosix(current.Item2, entry.Name)
                        planItem.SubDirectories.Add(New PlannedSubDirectory(nextRelSubDir, entryRel, entry.LastWriteUtc))
                        walkQueue.Enqueue(Tuple.Create(childRemote, nextRelSubDir, entryRel))
                    Else
                        Dim fileSize As Long = Math.Max(0L, entry.Size)
                        planItem.Files.Add(New PlannedPullFile(
                            JoinRemotePath(current.Item1, entry.Name),
                            current.Item2,
                            entry.Name,
                            entryRel,
                            fileSize,
                            entry.LastWriteUtc))
                        dirFiles += 1
                        dirBytes += fileSize
                    End If
                Next
                If dirFiles > 0 Then
                    AddTotals(job, dirFiles, dirBytes)
                End If
            End While

            plannedItems.Add(planItem)
        Next
        Return plannedItems
    End Function

    Private Async Function PullSingleFileAsync(job As JobRecord,
                                                 slot As SessionSlot,
                                                 remotePath As String,
                                                 expectedSize As Long,
                                                 localTargetDir As String,
                                                 fileName As String,
                                                 localCatalog As ISharePeerCopyLocalRootCatalog,
                                                 stillPermitted As Func(Of Boolean),
                                                 ct As CancellationToken,
                                                 Optional sourceLastWriteUtc As Nullable(Of DateTime) = Nothing,
                                                 Optional displayPath As String = Nothing) As Task(Of SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo))
        Dim inFlight As InFlightFile = BeginFile(job, If(String.IsNullOrEmpty(displayPath), fileName, displayPath), expectedSize)
        Try
        Dim beforeCommit As Func(Of String) = Function() CheckCanContinueReason(job, localCatalog, stillPermitted)
        Dim source As New SourceVersion(expectedSize, sourceLastWriteUtc)
        Try
            ' The reconnect happens inside the payload writer, so one .part file serves every attempt.
            Dim result As SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo) =
                Await SharePeerCopyAtomicWriter.WriteAndCommitAsync(
                    _options.Confinement,
                    job.LocalRootCanonical,
                    localTargetDir,
                    fileName,
                    -1L,
                    Function(destStream As Stream, token As CancellationToken) As Task(Of Long)
                        Return DownloadPayloadAsync(job, slot, remotePath, destStream, inFlight, source, token)
                    End Function,
                    job.Parts,
                    ct,
                    localCatalog,
                    beforeCommit,
                    lastWriteUtcAtCommit:=Function() source.LastWriteUtc).ConfigureAwait(False)
            If result.Ok Then AddFileDone(job)
            Return result
        Catch ex As SharePeerCopyTransferException
            Return SharePeerCopyLocalResult(Of SharePeerCopyCommitInfo).Fail(ex.Reason)
        End Try
        Finally
            EndFile(job, inFlight)
        End Try
    End Function

    ''' <summary>Fills the pull <c>.part</c> stream. One reconnect per file: it continues from the part's length, or
    ''' starts again from zero when the source changed or the peer cannot serve the offset.</summary>
    Private Async Function DownloadPayloadAsync(job As JobRecord,
                                                slot As SessionSlot,
                                                remotePath As String,
                                                destination As Stream,
                                                inFlight As InFlightFile,
                                                source As SourceVersion,
                                                ct As CancellationToken) As Task(Of Long)
        Dim progress As Action(Of Long) = Sub(delta As Long) AddBytesDone(job, inFlight, delta)
        Dim total As Long = 0
        Dim dropped As Boolean = False
        Try
            total = Await slot.Current.DownloadToStreamAsync(remotePath, destination, progress, ct).ConfigureAwait(False)
        Catch ex As SharePeerCopyTransferException When IsDisconnect(ex) AndAlso Not ct.IsCancellationRequested
            dropped = True
        End Try

        If dropped Then
            slot.Current = Await job.Pool.ReconnectAsync(slot.Current, ct).ConfigureAwait(False)
            Dim stat As SharePeerCopyRemoteEntry = Await slot.Current.StatAsync(remotePath, ct).ConfigureAwait(False)
            If stat Is Nothing OrElse stat.IsDirectory OrElse stat.IsSymbolicLink Then
                Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.SourceNotFound)
            End If
            Dim unchanged As Boolean = stat.Size = source.Size AndAlso
                source.LastWriteUtc.HasValue AndAlso stat.LastWriteUtc.HasValue AndAlso
                NormalizeTimestampUtc(source.LastWriteUtc.Value) = stat.LastWriteUtc.Value
            Dim confirmed As Long = destination.Length
            Dim resumable As ISharePeerCopyResumableSftpSession = TryCast(slot.Current, ISharePeerCopyResumableSftpSession)
            Dim continued As Boolean = False
            If unchanged AndAlso resumable IsNot Nothing AndAlso confirmed > 0 AndAlso confirmed <= source.Size Then
                AddBytesDoneDelta(job, inFlight, confirmed - inFlight.BytesDone)
                destination.Position = confirmed
                Try
                    total = confirmed + Await resumable.DownloadFromOffsetAsync(remotePath, destination, confirmed, progress, ct).ConfigureAwait(False)
                    continued = True
                Catch ex As SharePeerCopyTransferException When Not IsDisconnect(ex)
                    ' The peer refused the offset: start again below.
                End Try
            End If
            If Not continued Then
                AddBytesDoneDelta(job, inFlight, -inFlight.BytesDone)
                destination.SetLength(0)
                destination.Position = 0
                AdoptSourceVersion(job, inFlight, source, stat.Size, stat.LastWriteUtc)
                total = Await slot.Current.DownloadToStreamAsync(remotePath, destination, progress, ct).ConfigureAwait(False)
            End If
        End If

        If total <> source.Size Then Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
        Return total
    End Function

    Private Sub AdoptSourceVersion(job As JobRecord,
                                   inFlight As InFlightFile,
                                   source As SourceVersion,
                                   size As Long,
                                   lastWriteUtc As Nullable(Of DateTime))
        Dim delta As Long = size - source.Size
        If delta <> 0 Then
            AddTotals(job, 0, delta)
            SyncLock job.Gate
                inFlight.BytesTotal = Math.Max(0L, size)
            End SyncLock
        End If
        source.Size = size
        source.LastWriteUtc = lastWriteUtc
    End Sub

    ''' <summary>The offset a push may continue from after a reconnect, or 0 to start the file again. Bytes the peer
    ''' holds beyond the confirmed count were never acknowledged and are written again.</summary>
    Private Async Function ResolvePushResumeOffsetAsync(job As JobRecord,
                                                        session As ISharePeerCopySftpSession,
                                                        localFilePath As String,
                                                        remotePartPath As String,
                                                        inFlight As InFlightFile,
                                                        source As SourceVersion,
                                                        ct As CancellationToken) As Task(Of Long)
        Dim info As New FileInfo(localFilePath)
        If Not info.Exists Then Return 0
        If info.Length <> source.Size OrElse Not source.LastWriteUtc.HasValue OrElse info.LastWriteTimeUtc <> source.LastWriteUtc.Value Then
            AdoptSourceVersion(job, inFlight, source, info.Length, info.LastWriteTimeUtc)
            Return 0
        End If
        Dim confirmed As Long = inFlight.BytesDone
        If confirmed <= 0 OrElse confirmed > source.Size OrElse TypeOf session IsNot ISharePeerCopyResumableSftpSession Then Return 0
        Dim part As SharePeerCopyRemoteEntry = Await session.StatAsync(remotePartPath, ct).ConfigureAwait(False)
        If part Is Nothing OrElse part.IsDirectory OrElse part.IsSymbolicLink OrElse
           part.Size < confirmed OrElse part.Size > source.Size Then
            Return 0
        End If
        Return confirmed
    End Function

    ''' <summary>Deletes a kept <c>.part</c> when the job ends between two attempts. A lost session is dialed again
    ''' for a short time; an unreachable peer keeps the file.</summary>
    Private Shared Async Function DeleteKeptPartAsync(job As JobRecord, slot As SessionSlot, remotePartPath As String, sessionLost As Boolean) As Task
        Try
            If sessionLost Then
                Using cts As New CancellationTokenSource(KeptPartCleanupMs)
                    slot.Current = Await job.Pool.ReconnectAsync(slot.Current, cts.Token).ConfigureAwait(False)
                End Using
            End If
            Await slot.Current.DeletePartFileAsync(remotePartPath, CancellationToken.None).ConfigureAwait(False)
        Catch ex As Exception
        End Try
    End Function

    Private Shared Function IsDisconnect(ex As SharePeerCopyTransferException) As Boolean
        Return String.Equals(ex.Reason, RemoteControlPeerCopyReasons.PeerDisconnected, StringComparison.Ordinal)
    End Function

    Private Shared Function NewRemotePartName() As String
        Return ".fms-peercopy-" & Guid.NewGuid().ToString("N") & ".part"
    End Function

    Private Async Function ExecutePushAsync(job As JobRecord,
                                              slot As SessionSlot,
                                              localCatalog As ISharePeerCopyLocalRootCatalog,
                                              stillPermitted As Func(Of Boolean),
                                              ct As CancellationToken) As Task
        ' Phase 1: confined local pre-walk over all requested items with zero remote mutations.
        Dim plannedItems As List(Of PlannedPushItem) = PreWalkPushItems(job, localCatalog, stillPermitted, ct)

        ' Phase 2: open up to MaxWorkerLanesPerJob lanes and upload pre-walked files without modifying totals.
        Dim totalPlannedFiles As Integer = plannedItems.Sum(Function(p) p.Files.Count)
        Dim lanes As List(Of SessionSlot) = Await OpenWorkerLanesAsync(job, slot, totalPlannedFiles, ct).ConfigureAwait(False)
        Dim dirSlot As SessionSlot = lanes(0)

        Dim idx As Integer = 0
        While idx < plannedItems.Count
            EnsureCanContinue(job, localCatalog, stillPermitted, ct)

            If Not plannedItems(idx).IsDirectory Then
                Dim standaloneBatch As New List(Of PlannedPushItem)()
                While idx < plannedItems.Count AndAlso Not plannedItems(idx).IsDirectory
                    standaloneBatch.Add(plannedItems(idx))
                    idx += 1
                End While
                Await RunWorkOnLanesAsync(
                    lanes,
                    standaloneBatch,
                    Async Function(laneSlot As SessionSlot, planItem As PlannedPushItem, token As CancellationToken)
                        EnsureCanContinue(job, localCatalog, stillPermitted, token)
                        Dim singleFile As PlannedPushFile = planItem.Files(0)
                        Dim pushFile As Tuple(Of Boolean, String, Long, String) =
                            Await PushSingleFileAsync(job, laneSlot, singleFile.LocalPath, singleFile.ExpectedSize,
                                                      job.RemoteBasePath, singleFile.FileName,
                                                      localCatalog, stillPermitted, token,
                                                      singleFile.SourceLastWriteUtc, singleFile.RelativeDisplayPath).ConfigureAwait(False)
                        If pushFile.Item1 Then
                            AddCompleted(job, New RemoteControlPeerCopyCompletedItem(planItem.TopItem, pushFile.Item2, 1, pushFile.Item3, True))
                        Else
                            AddFailure(job, planItem.TopItem, planItem.TopItem, pushFile.Item4)
                            If IsFatalTransferReason(pushFile.Item4) Then
                                Throw New SharePeerCopyTransferException(pushFile.Item4)
                            End If
                        End If
                    End Function,
                    ct).ConfigureAwait(False)
                Continue While
            End If

            Dim folderPlan As PlannedPushItem = plannedItems(idx)
            idx += 1

            Dim targetTopName As String
            Try
                targetTopName = Await AllocateRemoteFolderExclusiveAsync(job, dirSlot, job.RemoteBasePath, folderPlan.TopItem, ct).ConfigureAwait(False)
            Catch ex As SharePeerCopyTransferException
                Dim mappedReason As String = RemapPushRemoteReason(ex.Reason)
                AddFailure(job, folderPlan.TopItem, folderPlan.TopItem, mappedReason)
                If IsFatalTransferReason(mappedReason) Then Throw New SharePeerCopyTransferException(mappedReason)
                Continue While
            End Try
            Dim targetTopRemote As String = JoinRemotePath(job.RemoteBasePath, targetTopName)

            Dim itemFiles As Long = 0
            Dim itemBytes As Long = 0
            Dim itemHadFailure As Integer = If(folderPlan.HadFailure, 1, 0)
            Dim createdRemoteDirs As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
                {String.Empty, targetTopRemote}
            }

            For Each subDir As PlannedSubDirectory In folderPlan.SubDirectories
                EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                Dim parentRemote As String = Nothing
                If Not createdRemoteDirs.TryGetValue(GetParentPosix(subDir.RelativePosix), parentRemote) Then
                    Continue For
                End If
                Dim remoteSub As String = JoinRemotePath(parentRemote, GetLeafPosix(subDir.RelativePosix))
                Try
                    Await RunWithReconnectAsync(
                        job, dirSlot,
                        Async Function(s, tok)
                            Await s.CreateDirectoryAsync(remoteSub, tok).ConfigureAwait(False)
                            Return True
                        End Function, ct).ConfigureAwait(False)
                Catch ex As SharePeerCopyTransferException
                    Dim mappedReason As String = RemapPushRemoteReason(ex.Reason)
                    Volatile.Write(itemHadFailure, 1)
                    AddFailure(job, folderPlan.TopItem, subDir.DisplayPath, mappedReason)
                    If IsFatalTransferReason(mappedReason) Then
                        AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), False))
                        Throw New SharePeerCopyTransferException(mappedReason)
                    End If
                    Continue For
                End Try
                createdRemoteDirs(subDir.RelativePosix) = remoteSub
            Next

            Dim folderWork As New List(Of Tuple(Of PlannedPushFile, String))()
            For Each f As PlannedPushFile In folderPlan.Files
                Dim remoteTargetDir As String = Nothing
                If Not createdRemoteDirs.TryGetValue(f.RelativeSubDirPosix, remoteTargetDir) Then
                    Volatile.Write(itemHadFailure, 1)
                    Continue For
                End If
                folderWork.Add(Tuple.Create(f, remoteTargetDir))
            Next

            Try
                Await RunWorkOnLanesAsync(
                    lanes,
                    folderWork,
                    Async Function(laneSlot As SessionSlot, work As Tuple(Of PlannedPushFile, String), token As CancellationToken)
                        EnsureCanContinue(job, localCatalog, stillPermitted, token)
                        Dim f As PlannedPushFile = work.Item1
                        Dim remoteTargetDir As String = work.Item2
                        Dim pushed As Tuple(Of Boolean, String, Long, String) =
                            Await PushSingleFileAsync(job, laneSlot, f.LocalPath, f.ExpectedSize,
                                                      remoteTargetDir, f.FileName, localCatalog, stillPermitted, token,
                                                      f.SourceLastWriteUtc, f.RelativeDisplayPath,
                                                      folderIsOwn:=True).ConfigureAwait(False)
                        If pushed.Item1 Then
                            Interlocked.Increment(itemFiles)
                            Interlocked.Add(itemBytes, pushed.Item3)
                        Else
                            Volatile.Write(itemHadFailure, 1)
                            AddFailure(job, folderPlan.TopItem, f.RelativeDisplayPath, pushed.Item4)
                            If IsFatalTransferReason(pushed.Item4) Then
                                Throw New SharePeerCopyTransferException(pushed.Item4)
                            End If
                        End If
                    End Function,
                    ct).ConfigureAwait(False)
            Catch ex As SharePeerCopyTransferException
                AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), False))
                Throw
            End Try

            ' Apply remote folder modified dates post-order (deepest child directories first, top-level folder last)
            ' after all nested uploads commit (FMSWIN-1600). Quiet best-effort if peer refuses directory mtime.
            For subIdx As Integer = folderPlan.SubDirectories.Count - 1 To 0 Step -1
                Dim subDir As PlannedSubDirectory = folderPlan.SubDirectories(subIdx)
                Dim remoteSubDir As String = Nothing
                If createdRemoteDirs.TryGetValue(subDir.RelativePosix, remoteSubDir) Then
                    Await TryApplyRemoteDirectoryLastWriteUtcAsync(dirSlot, remoteSubDir, subDir.SourceLastWriteUtc, ct).ConfigureAwait(False)
                End If
            Next
            Await TryApplyRemoteDirectoryLastWriteUtcAsync(dirSlot, targetTopRemote, folderPlan.SourceLastWriteUtc, ct).ConfigureAwait(False)

            AddCompleted(job, New RemoteControlPeerCopyCompletedItem(folderPlan.TopItem, targetTopName, Interlocked.Read(itemFiles), Interlocked.Read(itemBytes), Volatile.Read(itemHadFailure) = 0))
        End While
    End Function

    Private Function PreWalkPushItems(job As JobRecord,
                                      localCatalog As ISharePeerCopyLocalRootCatalog,
                                      stillPermitted As Func(Of Boolean),
                                      ct As CancellationToken) As List(Of PlannedPushItem)
        Dim plannedItems As New List(Of PlannedPushItem)()
        For Each topItem As String In job.Items
            EnsureCanContinue(job, localCatalog, stillPermitted, ct)
            Dim rawTopPath As String = Path.Combine(job.LocalBasePathCanonical, topItem)
            If SharePeerCopyLocalConfinement.IsReparsePointOnDisk(rawTopPath) Then
                AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceDenied)
                Continue For
            End If
            Dim localRel As String = CombinePosix(
                SharePeerCopyAtomicWriter.MakeRelativePosix(job.LocalRootCanonical, job.LocalBasePathCanonical), topItem)
            Dim localItemCheck As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveConfinedPath(
                job.LocalRootCanonical, localRel, SharePeerCopyLocalRole.Source, True, localCatalog)
            If Not localItemCheck.Ok Then
                AddFailure(job, topItem, topItem, localItemCheck.Reason)
                Continue For
            End If

            Dim localPath As String = localItemCheck.Value
            If File.Exists(localPath) Then
                Dim fileSize As Long
                Dim lastWriteUtc As DateTime
                Try
                    Dim info As New FileInfo(localPath)
                    fileSize = Math.Max(0L, info.Length)
                    lastWriteUtc = info.LastWriteTimeUtc
                Catch ex As UnauthorizedAccessException
                    AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceDenied)
                    Continue For
                Catch ex As FileNotFoundException
                    AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceNotFound)
                    Continue For
                Catch ex As IOException
                    AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.CopyFailed)
                    Continue For
                End Try
                AddTotals(job, 1, fileSize)
                Dim filePlan As New PlannedPushItem(topItem, isDirectory:=False)
                filePlan.Files.Add(New PlannedPushFile(localPath, String.Empty, topItem, topItem, fileSize, lastWriteUtc))
                plannedItems.Add(filePlan)
                Continue For
            End If

            If Not Directory.Exists(localPath) Then
                AddFailure(job, topItem, topItem, RemoteControlPeerCopyReasons.SourceNotFound)
                Continue For
            End If

            Dim planItem As New PlannedPushItem(topItem, isDirectory:=True, sourceLastWriteUtc:=TryReadLocalDirectoryLastWriteUtc(localPath))
            Dim visitedDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
                PersonalOfferedPathGuard.NormalizePath(localPath)
            }
            Dim queue As New Queue(Of Tuple(Of String, String, String))()
            queue.Enqueue(Tuple.Create(localPath, String.Empty, topItem))

            While queue.Count > 0
                EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                Dim current As Tuple(Of String, String, String) = queue.Dequeue()

                Dim childDirs As List(Of String) = Nothing
                Dim childFiles As List(Of String) = Nothing
                Try
                    childDirs = Directory.EnumerateDirectories(current.Item1).ToList()
                    childFiles = Directory.EnumerateFiles(current.Item1).ToList()
                Catch ex As UnauthorizedAccessException
                    planItem.HadFailure = True
                    AddFailure(job, topItem, current.Item3, RemoteControlPeerCopyReasons.SourceDenied)
                    Continue While
                Catch ex As IOException
                    planItem.HadFailure = True
                    AddFailure(job, topItem, current.Item3, RemoteControlPeerCopyReasons.CopyFailed)
                    Continue While
                End Try

                For Each childDir As String In childDirs
                    EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                    Dim name As String = Path.GetFileName(childDir)
                    Dim entryRel As String = current.Item3 & "/" & name
                    If SharePeerCopyLocalConfinement.IsReparsePointOnDisk(childDir) Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                        Continue For
                    End If
                    Dim dirCheck As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveConfinedPath(
                        job.LocalRootCanonical,
                        SharePeerCopyAtomicWriter.MakeRelativePosix(job.LocalRootCanonical, childDir),
                        SharePeerCopyLocalRole.Source, True, localCatalog)
                    If Not dirCheck.Ok Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, dirCheck.Reason)
                        Continue For
                    End If
                    Dim normChild As String = PersonalOfferedPathGuard.NormalizePath(dirCheck.Value)
                    If normChild.Length = 0 OrElse Not visitedDirs.Add(normChild) Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                        Continue For
                    End If
                    Dim nextRelSubDir As String = CombinePosix(current.Item2, name)
                    planItem.SubDirectories.Add(New PlannedSubDirectory(nextRelSubDir, entryRel, TryReadLocalDirectoryLastWriteUtc(dirCheck.Value)))
                    queue.Enqueue(Tuple.Create(dirCheck.Value, nextRelSubDir, entryRel))
                Next

                Dim dirFiles As Long = 0
                Dim dirBytes As Long = 0
                For Each childFile As String In childFiles
                    EnsureCanContinue(job, localCatalog, stillPermitted, ct)
                    Dim name As String = Path.GetFileName(childFile)
                    Dim entryRel As String = current.Item3 & "/" & name
                    If SharePeerCopyLocalConfinement.IsReparsePointOnDisk(childFile) Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                        Continue For
                    End If
                    Dim fileCheck As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveConfinedPath(
                        job.LocalRootCanonical,
                        SharePeerCopyAtomicWriter.MakeRelativePosix(job.LocalRootCanonical, childFile),
                        SharePeerCopyLocalRole.Source, True, localCatalog)
                    If Not fileCheck.Ok Then
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, fileCheck.Reason)
                        Continue For
                    End If
                    Dim fileSize As Long
                    Dim lastWriteUtc As DateTime
                    Try
                        Dim fInfo As New FileInfo(fileCheck.Value)
                        fileSize = Math.Max(0L, fInfo.Length)
                        lastWriteUtc = fInfo.LastWriteTimeUtc
                    Catch ex As UnauthorizedAccessException
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceDenied)
                        Continue For
                    Catch ex As FileNotFoundException
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.SourceNotFound)
                        Continue For
                    Catch ex As IOException
                        planItem.HadFailure = True
                        AddFailure(job, topItem, entryRel, RemoteControlPeerCopyReasons.CopyFailed)
                        Continue For
                    End Try
                    planItem.Files.Add(New PlannedPushFile(fileCheck.Value, current.Item2, name, entryRel, fileSize, lastWriteUtc))
                    dirFiles += 1
                    dirBytes += fileSize
                Next
                If dirFiles > 0 Then
                    AddTotals(job, dirFiles, dirBytes)
                End If
            End While

            plannedItems.Add(planItem)
        Next
        Return plannedItems
    End Function

    Private Async Function PushSingleFileAsync(job As JobRecord,
                                                 slot As SessionSlot,
                                                 localFilePath As String,
                                                 expectedSize As Long,
                                                 remoteTargetDir As String,
                                                 fileName As String,
                                                 localCatalog As ISharePeerCopyLocalRootCatalog,
                                                 stillPermitted As Func(Of Boolean),
                                                 ct As CancellationToken,
                                                 sourceLastWriteUtc As DateTime,
                                                 Optional displayPath As String = Nothing,
                                                 Optional folderIsOwn As Boolean = False) As Task(Of Tuple(Of Boolean, String, Long, String))
        Dim inFlight As InFlightFile = BeginFile(job, If(String.IsNullOrEmpty(displayPath), fileName, displayPath), expectedSize)
        Try
        Dim attempt As Integer = 0
        Dim source As New SourceVersion(expectedSize, sourceLastWriteUtc)
        Dim remotePartPath As String = JoinRemotePath(remoteTargetDir, NewRemotePartName())
        Dim resumeFrom As Long = 0
        While True
            Dim committed As Boolean = False
            Dim result As Tuple(Of Boolean, String, Long, String) = Nothing
            Dim cancelledEx As OperationCanceledException = Nothing
            Dim shouldRetry As Boolean = False
            Dim shouldRestart As Boolean = False
            Dim activeSession As ISharePeerCopySftpSession = slot.Current
            Try
                Dim uploaded As Long = 0
                Using src As New FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, useAsync:=True)
                    Dim progress As Action(Of Long) = Sub(delta As Long) AddBytesDone(job, inFlight, delta)
                    If resumeFrom > 0 Then
                        Dim resumable = DirectCast(activeSession, ISharePeerCopyResumableSftpSession)
                        uploaded = resumeFrom + Await resumable.UploadFromOffsetAsync(remotePartPath, src, resumeFrom, progress, ct).ConfigureAwait(False)
                    Else
                        uploaded = Await activeSession.UploadFromStreamAsync(remotePartPath, src, progress, ct).ConfigureAwait(False)
                    End If
                End Using
                ct.ThrowIfCancellationRequested()
                If uploaded <> source.Size Then
                    result = Tuple.Create(False, String.Empty, 0L, RemoteControlPeerCopyReasons.CopyFailed)
                Else
                    ' Verify remote stored size before committing rename (Finding 9).
                    Dim partStat As SharePeerCopyRemoteEntry = Await activeSession.StatAsync(remotePartPath, ct).ConfigureAwait(False)
                    If partStat Is Nothing OrElse partStat.IsDirectory OrElse partStat.IsSymbolicLink OrElse partStat.Size <> source.Size Then
                        result = Tuple.Create(False, String.Empty, 0L, RemoteControlPeerCopyReasons.CopyFailed)
                    Else
                        Dim abortReason As String = CheckCanContinueReason(job, localCatalog, stillPermitted)
                        If Not String.IsNullOrEmpty(abortReason) Then
                            TriggerAbort(job, abortReason)
                            ct.ThrowIfCancellationRequested()
                        End If
                        Dim normalizedUtc As DateTime = source.LastWriteUtc.GetValueOrDefault()
                        If normalizedUtc.Kind = DateTimeKind.Local Then
                            normalizedUtc = normalizedUtc.ToUniversalTime()
                        ElseIf normalizedUtc.Kind = DateTimeKind.Unspecified Then
                            normalizedUtc = DateTime.SpecifyKind(normalizedUtc, DateTimeKind.Utc)
                        End If
                        If SharePeerCopySshNetSession.IsValidSftpTimestamp(normalizedUtc) Then
                            Dim dateKept As Boolean = False
                            Try
                                Dim setSent As Boolean = Await activeSession.TrySetLastWriteTimeUtcAsync(remotePartPath, normalizedUtc, ct).ConfigureAwait(False)
                                If setSent Then
                                    Dim verifyStat As SharePeerCopyRemoteEntry = Await activeSession.StatAsync(remotePartPath, ct).ConfigureAwait(False)
                                    dateKept = verifyStat IsNot Nothing AndAlso SharePeerCopySshNetSession.TimestampsMatch(normalizedUtc, verifyStat.LastWriteUtc)
                                End If
                            Catch ex As OperationCanceledException
                                Throw
                            Catch ex As Exception
                                dateKept = False
                            End Try
                            If Not dateKept Then IncrementDateNotKept(job)
                        End If
                        Dim finalName As String = Await CommitRemoteFileNonOverwritingAsync(
                            job, activeSession, remotePartPath, remoteTargetDir, fileName, folderIsOwn, ct).ConfigureAwait(False)
                        committed = True
                        AddFileDone(job)
                        result = Tuple.Create(True, finalName, uploaded, String.Empty)
                    End If
                End If
            Catch ex As OperationCanceledException
                cancelledEx = ex
            Catch ex As SharePeerCopyTransferException
                If attempt = 0 AndAlso IsDisconnect(ex) AndAlso Not ct.IsCancellationRequested Then
                    shouldRetry = True
                ElseIf resumeFrom > 0 AndAlso Not IsDisconnect(ex) AndAlso
                       Not String.Equals(ex.Reason, RemoteControlPeerCopyReasons.DiskFull, StringComparison.Ordinal) Then
                    ' The peer refused writing at the offset.
                    shouldRestart = True
                Else
                    result = Tuple.Create(False, String.Empty, 0L, RemapPushRemoteReason(ex.Reason))
                End If
            Catch ex As Exception
                result = Tuple.Create(False, String.Empty, 0L, RemoteControlPeerCopyReasons.CopyFailed)
            End Try
            If Not committed AndAlso Not shouldRetry Then
                Try
                    Await activeSession.DeletePartFileAsync(remotePartPath, CancellationToken.None).ConfigureAwait(False)
                Catch ex As Exception
                End Try
            End If
            If cancelledEx IsNot Nothing Then Throw cancelledEx
            If shouldRestart Then
                AddBytesDoneDelta(job, inFlight, -inFlight.BytesDone)
                resumeFrom = 0
                remotePartPath = JoinRemotePath(remoteTargetDir, NewRemotePartName())
                Continue While
            End If
            If shouldRetry Then
                Dim failure As Exception = Nothing
                Dim reconnected As Boolean = False
                Try
                    slot.Current = Await job.Pool.ReconnectAsync(slot.Current, ct).ConfigureAwait(False)
                    reconnected = True
                    attempt += 1
                    resumeFrom = Await ResolvePushResumeOffsetAsync(
                        job, slot.Current, localFilePath, remotePartPath, inFlight, source, ct).ConfigureAwait(False)
                Catch ex As Exception
                    failure = ex
                End Try
                If failure IsNot Nothing Then
                    Await DeleteKeptPartAsync(job, slot, remotePartPath, sessionLost:=Not reconnected).ConfigureAwait(False)
                    If TypeOf failure Is OperationCanceledException Then
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
                    End If
                    Dim transfer As SharePeerCopyTransferException = TryCast(failure, SharePeerCopyTransferException)
                    Return Tuple.Create(False, String.Empty, 0L,
                                        If(transfer Is Nothing, RemoteControlPeerCopyReasons.CopyFailed, RemapPushRemoteReason(transfer.Reason)))
                End If
                If resumeFrom = 0 Then
                    Await DeleteKeptPartAsync(job, slot, remotePartPath, sessionLost:=False).ConfigureAwait(False)
                    AddBytesDoneDelta(job, inFlight, -inFlight.BytesDone)
                    remotePartPath = JoinRemotePath(remoteTargetDir, NewRemotePartName())
                End If
                Continue While
            End If
            Return result
        End While
        Return Tuple.Create(False, String.Empty, 0L, RemoteControlPeerCopyReasons.CopyFailed)
        Finally
            EndFile(job, inFlight)
        End Try
    End Function

    Private Shared Function NormalizeTimestampUtc(value As DateTime) As DateTime
        If value.Kind = DateTimeKind.Local Then Return value.ToUniversalTime()
        If value.Kind = DateTimeKind.Unspecified Then Return DateTime.SpecifyKind(value, DateTimeKind.Utc)
        Return value
    End Function

    Private Shared Function TryReadLocalDirectoryLastWriteUtc(localDir As String) As Nullable(Of DateTime)
        If String.IsNullOrEmpty(localDir) Then Return Nothing
        Try
            Dim utc As DateTime = NormalizeTimestampUtc(Directory.GetLastWriteTimeUtc(localDir))
            If Not SharePeerCopySshNetSession.IsValidSftpTimestamp(utc) Then Return Nothing
            Return utc
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentOutOfRangeException
            Return Nothing
        End Try
    End Function

    Private Shared Sub TryApplyLocalDirectoryLastWriteUtc(localDir As String, lastWriteUtc As Nullable(Of DateTime))
        If String.IsNullOrEmpty(localDir) OrElse Not lastWriteUtc.HasValue Then Return
        Dim utc As DateTime = NormalizeTimestampUtc(lastWriteUtc.Value)
        If Not SharePeerCopySshNetSession.IsValidSftpTimestamp(utc) Then Return
        Try
            Directory.SetLastWriteTimeUtc(localDir, utc)
        Catch ex As Exception When TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentOutOfRangeException
        End Try
    End Sub

    Private Shared Async Function TryApplyRemoteDirectoryLastWriteUtcAsync(slot As SessionSlot,
                                                                           remoteDir As String,
                                                                           lastWriteUtc As Nullable(Of DateTime),
                                                                           ct As CancellationToken) As Task
        If slot Is Nothing OrElse slot.Current Is Nothing OrElse String.IsNullOrEmpty(remoteDir) OrElse Not lastWriteUtc.HasValue Then Return
        Dim utc As DateTime = NormalizeTimestampUtc(lastWriteUtc.Value)
        If Not SharePeerCopySshNetSession.IsValidSftpTimestamp(utc) Then Return
        Try
            Await slot.Current.TrySetLastWriteTimeUtcAsync(remoteDir, utc, ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            ' Quiet best-effort: peer refusing directory mtime never fails a verified copy.
        End Try
    End Function

    Private Async Function RunWithReconnectAsync(Of T)(job As JobRecord,
                                                     slot As SessionSlot,
                                                     opAsync As Func(Of ISharePeerCopySftpSession, CancellationToken, Task(Of T)),
                                                     ct As CancellationToken) As Task(Of T)
        Dim shouldReconnect As Boolean = False
        Try
            Return Await opAsync.Invoke(slot.Current, ct).ConfigureAwait(False)
        Catch ex As SharePeerCopyTransferException When String.Equals(ex.Reason, RemoteControlPeerCopyReasons.PeerDisconnected, StringComparison.Ordinal) AndAlso Not ct.IsCancellationRequested
            shouldReconnect = True
        End Try
        If shouldReconnect Then
            slot.Current = Await job.Pool.ReconnectAsync(slot.Current, ct).ConfigureAwait(False)
            Return Await opAsync.Invoke(slot.Current, ct).ConfigureAwait(False)
        End If
        Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.PeerDisconnected)
    End Function

    Private Shared Function GetRemoteDirLock(peerFp As String, remoteDir As String) As SemaphoreSlim
        Dim key As String = If(peerFp, String.Empty) & vbNullChar & If(remoteDir, String.Empty).TrimEnd("/"c)
        Return RemoteDirLocks.GetOrAdd(key, Function(k) New SemaphoreSlim(1, 1))
    End Function

    Private Async Function AllocateRemoteFolderExclusiveAsync(job As JobRecord,
                                                              slot As SessionSlot,
                                                              remoteDir As String,
                                                              wantedName As String,
                                                              ct As CancellationToken) As Task(Of String)
        Dim dirLock As SemaphoreSlim = GetRemoteDirLock(job.PeerHostKeyFingerprint, remoteDir)
        Await dirLock.WaitAsync(ct).ConfigureAwait(False)
        Try
            Dim dot As Integer = wantedName.LastIndexOf("."c)
            Dim baseName As String = If(dot > 0, wantedName.Substring(0, dot), wantedName)
            Dim ext As String = If(dot > 0, wantedName.Substring(dot), String.Empty)
            For n As Integer = 1 To FreeNameRule.LastNumber
                Dim candidate As String = If(n = 1, wantedName, baseName & " (" & n.ToString(CultureInfo.InvariantCulture) & ")" & ext)
                Dim remotePath As String = JoinRemotePath(remoteDir, candidate)
                Dim created As Boolean = Await RunWithReconnectAsync(
                    job, slot, Function(s, tok) s.TryCreateDirectoryExclusiveAsync(remotePath, tok), ct).ConfigureAwait(False)
                If created Then Return candidate
            Next
            Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.DestinationDenied)
        Finally
            dirLock.Release()
        End Try
    End Function

    Private Shared Async Function CommitRemoteFileNonOverwritingAsync(job As JobRecord,
                                                                      session As ISharePeerCopySftpSession,
                                                                      remotePartPath As String,
                                                                      remoteTargetDir As String,
                                                                      wantedFileName As String,
                                                                      folderIsOwn As Boolean,
                                                                      ct As CancellationToken) As Task(Of String)
        ' A folder this job has just created exclusively has no other writer and no two files of one name, so the
        ' lock is skipped there: its round trips ran one file at a time and held back every lane.
        Dim dirLock As SemaphoreSlim = If(folderIsOwn, Nothing, GetRemoteDirLock(job.PeerHostKeyFingerprint, remoteTargetDir))
        If dirLock IsNot Nothing Then Await dirLock.WaitAsync(ct).ConfigureAwait(False)
        Dim remoteLockPath As String = JoinRemotePath(remoteTargetDir, RemoteCommitLockName)
        Dim holdsRemoteLock As Boolean = False
        Dim committedName As String = String.Empty
        Dim deferredEx As Exception = Nothing
        Try
            For lockAttempt As Integer = 1 To If(folderIsOwn, 0, MaxRemoteLockAttempts)
                ct.ThrowIfCancellationRequested()
                If Await session.TryCreateDirectoryExclusiveAsync(remoteLockPath, ct).ConfigureAwait(False) Then
                    holdsRemoteLock = True
                    Exit For
                End If
                Await Task.Delay(RemoteLockRetryDelayMs, ct).ConfigureAwait(False)
            Next

            For attempt As Integer = 1 To MaxRemoteCommitAttempts
                ct.ThrowIfCancellationRequested()
                Dim finalName As String = Await ChooseRemoteFreeNameAsync(session, remoteTargetDir, wantedFileName, ct).ConfigureAwait(False)
                Dim remoteFinalPath As String = JoinRemotePath(remoteTargetDir, finalName)
                Dim conflictCheck As Boolean = False
                Try
                    Await session.RenameAsync(remotePartPath, remoteFinalPath, ct).ConfigureAwait(False)
                    committedName = finalName
                    Exit For
                Catch ex As SharePeerCopyTransferException When String.Equals(ex.Reason, RemoteControlPeerCopyReasons.CopyFailed, StringComparison.Ordinal)
                    conflictCheck = True
                End Try
                If conflictCheck Then
                    If Await session.ExistsAsync(remoteFinalPath, ct).ConfigureAwait(False) Then
                        Continue For
                    End If
                    Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
                End If
            Next
            If committedName.Length = 0 Then
                Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.CopyFailed)
            End If
        Catch ex As Exception
            deferredEx = ex
        End Try
        If holdsRemoteLock Then
            Try
                Await session.RemoveDirectoryAsync(remoteLockPath, CancellationToken.None).ConfigureAwait(False)
            Catch ex As Exception
            End Try
        End If
        dirLock?.Release()
        If deferredEx IsNot Nothing Then
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(deferredEx).Throw()
        End If
        Return committedName
    End Function

    Private Shared Function RemapPushRemoteReason(reason As String) As String
        If String.Equals(reason, RemoteControlPeerCopyReasons.SourceDenied, StringComparison.Ordinal) OrElse
           String.Equals(reason, RemoteControlPeerCopyReasons.SourceNotFound, StringComparison.Ordinal) Then
            Return RemoteControlPeerCopyReasons.DestinationDenied
        End If
        Return reason
    End Function

    Private Shared Async Function ChooseRemoteFreeNameAsync(session As ISharePeerCopySftpSession,
                                                            remoteDir As String,
                                                            wantedName As String,
                                                            ct As CancellationToken) As Task(Of String)
        If Not Await session.ExistsAsync(JoinRemotePath(remoteDir, wantedName), ct).ConfigureAwait(False) Then
            Return wantedName
        End If
        Dim dot As Integer = wantedName.LastIndexOf("."c)
        Dim baseName As String = If(dot > 0, wantedName.Substring(0, dot), wantedName)
        Dim ext As String = If(dot > 0, wantedName.Substring(dot), String.Empty)
        For n As Integer = 2 To FreeNameRule.LastNumber
            Dim candidate As String = baseName & " (" & n.ToString(CultureInfo.InvariantCulture) & ")" & ext
            If Not Await session.ExistsAsync(JoinRemotePath(remoteDir, candidate), ct).ConfigureAwait(False) Then
                Return candidate
            End If
        Next
        Throw New SharePeerCopyTransferException(RemoteControlPeerCopyReasons.DestinationDenied)
    End Function

    ' ---- helpers --------------------------------------------------------------------------------------------------

    Private Function ValidateLocalRootStillUsable(job As JobRecord, localCatalog As ISharePeerCopyLocalRootCatalog) As String
        If localCatalog Is Nothing Then Return String.Empty
        Dim isPull As Boolean = String.Equals(job.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
        Dim localRole As SharePeerCopyLocalRole = If(isPull, SharePeerCopyLocalRole.Destination, SharePeerCopyLocalRole.Source)
        Dim deniedReason As String = If(isPull, RemoteControlPeerCopyReasons.DestinationDenied, RemoteControlPeerCopyReasons.SourceDenied)
        Dim res As SharePeerCopyLocalResult(Of String) = _options.Confinement.ResolveRoot(localCatalog, job.LocalResourceId, localRole)
        If Not res.Ok Then
            If String.Equals(res.Reason, RemoteControlPeerCopyReasons.PinRequired, StringComparison.Ordinal) Then
                Return RemoteControlPeerCopyReasons.PinRequired
            End If
            If String.Equals(res.Reason, RemoteControlPeerCopyReasons.ResourceNotFound, StringComparison.Ordinal) Then
                Return deniedReason
            End If
            Return res.Reason
        End If
        If Not String.Equals(res.Value, job.LocalRootCanonical, StringComparison.OrdinalIgnoreCase) Then
            Return deniedReason
        End If
        Return String.Empty
    End Function

    Private Function CheckCanContinueReason(job As JobRecord,
                                            localCatalog As ISharePeerCopyLocalRootCatalog,
                                            stillPermitted As Func(Of Boolean)) As String
        If stillPermitted IsNot Nothing Then
            Dim ok As Boolean = False
            Try
                ok = stillPermitted.Invoke()
            Catch ex As Exception
                ok = False
            End Try
            If Not ok Then Return RemoteControlRefusal.NotPermitted.Token
        End If
        Return ValidateLocalRootStillUsable(job, localCatalog)
    End Function

    Private Sub EnsureCanContinue(job As JobRecord,
                                  localCatalog As ISharePeerCopyLocalRootCatalog,
                                  stillPermitted As Func(Of Boolean),
                                  ct As CancellationToken)
        ct.ThrowIfCancellationRequested()
        Dim reason As String = CheckCanContinueReason(job, localCatalog, stillPermitted)
        If Not String.IsNullOrEmpty(reason) Then
            TriggerAbort(job, reason)
            ct.ThrowIfCancellationRequested()
        End If
    End Sub

    Private Sub TriggerAbort(job As JobRecord, reason As String)
        Dim shouldAbortTransport As Boolean = False
        SyncLock job.Gate
            If job.State <> RemoteControlPeerCopyState.Running Then Return
            If job.AbortReason.Length = 0 AndAlso Not String.IsNullOrEmpty(reason) Then
                job.AbortReason = reason
            End If
            shouldAbortTransport = True
        End SyncLock
        Try
            job.Cts.Cancel()
        Catch ex As ObjectDisposedException
        End Try
        If Not shouldAbortTransport Then Return
        If String.Equals(job.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal) Then
            job.Pool.AbortAll()
        Else
            Dim graceMs As Integer = Math.Min(500, Math.Max(50, CInt(_options.CancelWaitTimeout.TotalMilliseconds) \ 2))
            Dim ignored As Task = Task.Run(
                Async Function()
                    Try
                        Using graceCts As New CancellationTokenSource(graceMs)
                            Await job.DoneTcs.Task.WaitAsync(graceCts.Token).ConfigureAwait(False)
                        End Using
                    Catch ex As OperationCanceledException
                        job.Pool.AbortAll()
                    End Try
                End Function)
        End If
    End Sub

    Private Function FindOwnedJob(controllerId As String, jobId As String) As JobRecord
        Dim key As String = MakeJobKey(controllerId, jobId)
        SyncLock _gate
            Dim active As JobRecord = Nothing
            If _activeJobs.TryGetValue(key, active) Then Return active
            PruneTerminalRingLocked(_options.UtcNow.Invoke())
            Dim node As LinkedListNode(Of TerminalEntry) = Nothing
            If _terminalByKey.TryGetValue(key, node) Then Return node.Value.Record
            Return Nothing
        End SyncLock
    End Function

    Private Sub PruneTerminalRingLocked(nowUtc As DateTimeOffset)
        While _terminalRing.First IsNot Nothing
            Dim oldest As TerminalEntry = _terminalRing.First.Value
            Dim expired As Boolean = (nowUtc - oldest.TerminatedAtUtc) >= _options.TerminalRetention
            Dim overflow As Boolean = _terminalRing.Count > _ringCapacity
            If Not expired AndAlso Not overflow Then Exit While
            _terminalByKey.Remove(oldest.Key)
            _terminalRing.RemoveFirst()
        End While
    End Sub

    Private Sub AddTotals(job As JobRecord, files As Long, bytes As Long)
        SyncLock job.Gate
            job.FilesTotal += files
            job.BytesTotal += bytes
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Sub AddFileDone(job As JobRecord)
        SyncLock job.Gate
            job.FilesDone += 1
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Sub IncrementDateNotKept(job As JobRecord)
        SyncLock job.Gate
            job.DateNotKeptCount += 1
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Sub AddBytesDone(job As JobRecord, file As InFlightFile, delta As Long)
        If delta <= 0 Then Return
        AddBytesDoneDelta(job, file, delta)
    End Sub

    ''' <summary>Moves the job total and the file's own counter together, so a retry rolls both back.</summary>
    Private Sub AddBytesDoneDelta(job As JobRecord, file As InFlightFile, delta As Long)
        If delta = 0 Then Return
        SyncLock job.Gate
            job.BytesDone = Math.Max(0L, job.BytesDone + delta)
            file.BytesDone = Math.Max(0L, file.BytesDone + delta)
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Function BeginFile(job As JobRecord, name As String, bytesTotal As Long) As InFlightFile
        Dim file As New InFlightFile(If(name, String.Empty), bytesTotal)
        SyncLock job.Gate
            job.CurrentFile = file.Path
            job.InFlight.Add(file)
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
        Return file
    End Function

    Private Sub EndFile(job As JobRecord, file As InFlightFile)
        SyncLock job.Gate
            job.InFlight.Remove(file)
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Sub AddCompleted(job As JobRecord, item As RemoteControlPeerCopyCompletedItem)
        SyncLock job.Gate
            job.CompletedItems.Add(item)
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Sub AddFailure(job As JobRecord, item As String, path As String, reason As String)
        SyncLock job.Gate
            job.Failures.Add(New RemoteControlPeerCopyFailure(item, path, reason))
            job.UpdatedAtUtc = _options.UtcNow.Invoke()
        End SyncLock
    End Sub

    Private Shared Function GetFilesDone(job As JobRecord) As Long
        SyncLock job.Gate
            Return job.FilesDone
        End SyncLock
    End Function

    Private Shared Function CheckPermitted(context As SharePeerCopyStartContext) As Boolean
        If context.StillPermitted IsNot Nothing Then
            Try
                If Not context.StillPermitted.Invoke() Then Return False
            Catch ex As Exception
                Return False
            End Try
        End If
        If context.PermissionWatch IsNot Nothing AndAlso Not context.PermissionWatch.IsPermitted Then
            Return False
        End If
        Return True
    End Function

    Private Shared Function IsFatalTransferReason(reason As String) As Boolean
        Select Case reason
            Case RemoteControlPeerCopyReasons.HostKeyMismatch,
                 RemoteControlPeerCopyReasons.PinRequired,
                 RemoteControlPeerCopyReasons.DiskFull,
                 RemoteControlPeerCopyReasons.PeerDisconnected,
                 RemoteControlPeerCopyReasons.DestinationDenied,
                 RemoteControlRefusal.NotPermitted.Token
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function BuildAcceptedAnswer(jobId As String, direction As String) As RemoteControlAnswer
        Dim json As String = WriteJson(
            Sub(w As Utf8JsonWriter)
                w.WriteStartObject()
                w.WriteString("jobId", jobId)
                w.WriteString("state", RemoteControlPeerCopyStates.Token(RemoteControlPeerCopyState.Running))
                w.WriteString("direction", direction)
                w.WriteString("transport", RemoteControlPeerCopyLimits.TransportDirect)
                w.WriteEndObject()
            End Sub)
        Return RemoteControlAnswer.Accepted(json)
    End Function

    Private Shared Function BuildCancelAnswer(jobId As String, cancelled As Boolean) As RemoteControlAnswer
        Dim json As String = WriteJson(
            Sub(w As Utf8JsonWriter)
                w.WriteStartObject()
                w.WriteString("jobId", jobId)
                w.WriteBoolean("cancelled", cancelled)
                w.WriteEndObject()
            End Sub)
        Return RemoteControlAnswer.Done(json)
    End Function

    Private Shared Function SerializeStatusData(jobId As String,
                                                stateToken As String,
                                                direction As String,
                                                filesDone As Long,
                                                filesTotal As Long,
                                                bytesDone As Long,
                                                bytesTotal As Long,
                                                currentFile As String,
                                                currentFiles As RemoteControlPeerCopyCurrentFile(),
                                                completedCount As Integer,
                                                failedCount As Integer,
                                                completedItems As RemoteControlPeerCopyCompletedItem(),
                                                itemStart As Integer,
                                                itemCount As Integer,
                                                moreCompleted As Boolean,
                                                failures As RemoteControlPeerCopyFailure(),
                                                failStart As Integer,
                                                failCount As Integer,
                                                moreFailures As Boolean,
                                                reason As String,
                                                updatedAt As String,
                                                doneAt As String) As String
        Return WriteJson(
            Sub(w As Utf8JsonWriter)
                w.WriteStartObject()
                w.WriteString("jobId", jobId)
                w.WriteString("state", stateToken)
                w.WriteString("direction", direction)
                w.WriteString("transport", RemoteControlPeerCopyLimits.TransportDirect)
                w.WriteNumber("filesDone", filesDone)
                w.WriteNumber("filesTotal", filesTotal)
                w.WriteNumber("bytesDone", bytesDone)
                w.WriteNumber("bytesTotal", bytesTotal)
                w.WriteString("currentFile", currentFile)
                If currentFiles IsNot Nothing Then
                    w.WritePropertyName("currentFiles")
                    w.WriteStartArray()
                    For Each file As RemoteControlPeerCopyCurrentFile In currentFiles
                        w.WriteStartObject()
                        w.WriteString("path", file.Path)
                        w.WriteNumber("bytesDone", file.BytesDone)
                        w.WriteNumber("bytesTotal", file.BytesTotal)
                        w.WriteEndObject()
                    Next
                    w.WriteEndArray()
                End If
                w.WriteNumber("completedCount", completedCount)
                w.WriteNumber("failedCount", failedCount)
                w.WritePropertyName("completedItems")
                w.WriteStartArray()
                For i As Integer = itemStart To itemStart + itemCount - 1
                    Dim c As RemoteControlPeerCopyCompletedItem = completedItems(i)
                    w.WriteStartObject()
                    w.WriteString("name", c.Name)
                    w.WriteString("targetName", c.TargetName)
                    w.WriteNumber("files", c.Files)
                    w.WriteNumber("bytes", c.Bytes)
                    w.WriteBoolean("verified", c.Verified)
                    w.WriteEndObject()
                Next
                w.WriteEndArray()
                w.WriteBoolean("moreCompleted", moreCompleted)
                w.WritePropertyName("failures")
                w.WriteStartArray()
                For i As Integer = failStart To failStart + failCount - 1
                    Dim f As RemoteControlPeerCopyFailure = failures(i)
                    w.WriteStartObject()
                    w.WriteString("item", f.Item)
                    w.WriteString("path", f.Path)
                    w.WriteString("reason", f.Reason)
                    w.WriteEndObject()
                Next
                w.WriteEndArray()
                w.WriteBoolean("moreFailures", moreFailures)
                w.WriteString("reason", reason)
                w.WriteString("updatedAt", updatedAt)
                w.WriteString("doneAt", doneAt)
                w.WriteEndObject()
            End Sub)
    End Function

    Private Shared Function AnswerForReason(reason As String) As RemoteControlAnswer
        Select Case reason
            Case RemoteControlRefusal.BadArgument.Token
                Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
            Case RemoteControlRefusal.NotPermitted.Token
                Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
            Case RemoteControlRefusal.Busy.Token,
                 RemoteControlPeerCopyReasons.NotFound,
                 RemoteControlPeerCopyReasons.SourceDenied,
                 RemoteControlPeerCopyReasons.DestinationDenied,
                 RemoteControlPeerCopyReasons.PinRequired,
                 RemoteControlPeerCopyReasons.ProtectionUnsupported,
                 RemoteControlPeerCopyReasons.HostKeyMismatch
                Return RefusedAnswer(reason, "Peer-copy request refused.")
            Case Else
                Return RemoteControlAnswer.Failed(If(String.IsNullOrEmpty(reason), RemoteControlPeerCopyReasons.CopyFailed, reason),
                                                  "Peer-copy request failed.", 1)
        End Select
    End Function

    Private Shared Function RefusedAnswer(reason As String, message As String) As RemoteControlAnswer
        Return RemoteControlAnswer.Create(RemoteControlStatus.Refused, 11, reason, message, Nothing)
    End Function

    Private Shared Function WriteJson(write As Action(Of Utf8JsonWriter)) As String
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                write.Invoke(writer)
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    Private Shared Function FormatUtc(moment As DateTimeOffset) As String
        Return moment.UtcDateTime.ToString(Rfc3339Format, CultureInfo.InvariantCulture)
    End Function

    Private Shared Function MakeJobKey(controllerId As String, jobId As String) As String
        Return controllerId & vbNullChar & jobId
    End Function

    Private Shared Function JoinRemotePath(basePath As String, segment As String) As String
        Dim b As String = If(basePath, String.Empty).Replace("\"c, "/"c).TrimEnd("/"c)
        Dim s As String = If(segment, String.Empty).Replace("\"c, "/"c).Trim("/"c)
        If b.Length = 0 Then b = "/"
        If s.Length = 0 Then Return b
        Return If(b = "/", "/" & s, b & "/" & s)
    End Function

    Private Shared Function CombinePosix(basePath As String, segment As String) As String
        Dim b As String = If(basePath, String.Empty).Trim("/"c)
        Dim s As String = If(segment, String.Empty).Trim("/"c)
        If b.Length = 0 Then Return s
        If s.Length = 0 Then Return b
        Return b & "/" & s
    End Function

    Private Shared Function GetParentPosix(relPosix As String) As String
        If String.IsNullOrEmpty(relPosix) Then Return String.Empty
        Dim idx As Integer = relPosix.LastIndexOf("/"c)
        Return If(idx > 0, relPosix.Substring(0, idx), String.Empty)
    End Function

    Private Shared Function GetLeafPosix(relPosix As String) As String
        If String.IsNullOrEmpty(relPosix) Then Return String.Empty
        Dim idx As Integer = relPosix.LastIndexOf("/"c)
        Return If(idx >= 0, relPosix.Substring(idx + 1), relPosix)
    End Function

End Class
#End If
