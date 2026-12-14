#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' Targeted sealed file delivery & receiving inside ExchangeDeviceAgent (DEVICE-EXCHANGE 1.36, items HT-HZ, FMSWIN-0801).
' Logs carry only 8-hex tags (`ExchangeIds.ForLog`), counts, and reason/error names - never clear file names or raw transferIds.
' Received files go exclusively through FileInboxReceiver into ClipboardSettings.ReceivedFolder(); system clipboard is never touched.

Friend NotInheritable Class ExchangeFilesReceivedEventArgs
    Inherits EventArgs

    Public ReadOnly TransferId As String
    Public ReadOnly SourceDeviceId As String
    Public ReadOnly SourceDeviceName As String
    Public ReadOnly FilePaths As IReadOnlyList(Of String)
    Public ReadOnly DestinationFolder As String

    Public Sub New(transferId As String, sourceDeviceId As String, sourceDeviceName As String,
                   filePaths As IReadOnlyList(Of String), destinationFolder As String)
        Me.TransferId = If(transferId, "")
        Me.SourceDeviceId = If(sourceDeviceId, "")
        Me.SourceDeviceName = If(sourceDeviceName, "")
        Me.FilePaths = If(filePaths, Array.Empty(Of String)())
        Me.DestinationFolder = If(destinationFolder, "")
    End Sub

End Class

Friend Enum ExchangeFileSendOutcome
    Stored = 0
    Delivered = 1
    CancelledByReceiverOrSender = 2
    TimedOutWaiting = 3
    Offline = 4
    UnsupportedByServer = 5
    TargetNotEligible = 6
    MissingOwnKey = 7
    TooLarge = 8
    Refused = 9
    IOFailed = 10
    Protocol = 11
End Enum

Friend NotInheritable Class ExchangeFileSendResult

    Public ReadOnly Outcome As ExchangeFileSendOutcome
    Public ReadOnly TransferId As String
    Public ReadOnly StoredAt As String
    Public ReadOnly Refusal As ExchangeRefusal
    Public ReadOnly RefusalReason As String
    Public ReadOnly FileCount As Integer
    Public ReadOnly ClearBytes As Long
    Public ReadOnly SealedBytes As Long

    Public Sub New(outcome As ExchangeFileSendOutcome, Optional transferId As String = "", Optional storedAt As String = "",
                   Optional refusal As ExchangeRefusal = ExchangeRefusal.Unknown, Optional refusalReason As String = "",
                   Optional fileCount As Integer = 0, Optional clearBytes As Long = 0, Optional sealedBytes As Long = 0)
        Me.Outcome = outcome
        Me.TransferId = If(transferId, "")
        Me.StoredAt = If(storedAt, "")
        Me.Refusal = refusal
        Me.RefusalReason = If(refusalReason, "")
        Me.FileCount = fileCount
        Me.ClearBytes = clearBytes
        Me.SealedBytes = sealedBytes
    End Sub

End Class

Friend NotInheritable Class ExchangeFileOutgoingEntry

    Public ReadOnly TransferId As String
    Public ReadOnly TargetDeviceId As String
    Public ReadOnly TargetDeviceName As String
    Public ReadOnly Stage As String
    Public ReadOnly SealedSize As Long
    Public ReadOnly StoredAt As String
    Public ReadOnly UpdatedAt As String
    Public ReadOnly ExpiresAt As String
    Public ReadOnly FileNames As IReadOnlyList(Of String)
    Public ReadOnly TotalClearBytes As Long
    Public ReadOnly ManifestReadable As Boolean

    Public Sub New(transferId As String, targetDeviceId As String, targetDeviceName As String, stage As String,
                   sealedSize As Long, storedAt As String, updatedAt As String, expiresAt As String,
                   fileNames As IReadOnlyList(Of String), totalClearBytes As Long, manifestReadable As Boolean)
        Me.TransferId = If(transferId, "")
        Me.TargetDeviceId = If(targetDeviceId, "")
        Me.TargetDeviceName = If(targetDeviceName, "")
        Me.Stage = If(stage, "")
        Me.SealedSize = sealedSize
        Me.StoredAt = If(storedAt, "")
        Me.UpdatedAt = If(updatedAt, "")
        Me.ExpiresAt = If(expiresAt, "")
        Me.FileNames = If(fileNames, Array.Empty(Of String)())
        Me.TotalClearBytes = totalClearBytes
        Me.ManifestReadable = manifestReadable
    End Sub

End Class

Friend NotInheritable Class ExchangeFileQueueResult

    Public ReadOnly Succeeded As Boolean
    Public ReadOnly FailureCode As String
    Public ReadOnly RefusalReason As String
    Public ReadOnly Entries As IReadOnlyList(Of ExchangeFileOutgoingEntry)

    Public Sub New(succeeded As Boolean, Optional failureCode As String = "", Optional refusalReason As String = "",
                   Optional entries As IReadOnlyList(Of ExchangeFileOutgoingEntry) = Nothing)
        Me.Succeeded = succeeded
        Me.FailureCode = If(failureCode, "")
        Me.RefusalReason = If(refusalReason, "")
        Me.Entries = If(entries, Array.Empty(Of ExchangeFileOutgoingEntry)())
    End Sub

End Class

Friend NotInheritable Class ExchangeFileCancelResult

    Public ReadOnly Succeeded As Boolean
    Public ReadOnly FailureCode As String
    Public ReadOnly RefusalReason As String
    Public ReadOnly TransferId As String

    Public Sub New(succeeded As Boolean, Optional transferId As String = "", Optional failureCode As String = "", Optional refusalReason As String = "")
        Me.Succeeded = succeeded
        Me.TransferId = If(transferId, "")
        Me.FailureCode = If(failureCode, "")
        Me.RefusalReason = If(refusalReason, "")
    End Sub

End Class

Partial Friend NotInheritable Class ExchangeDeviceAgent

    Private Const FileRequestTimeoutMs As Integer = 15000
    Private Const FileIdleMs As Integer = 60000
    Private Const FileTickMs As Integer = 60000
    Private Const FileMaxPasses As Integer = 8
    Private Const FileStatePollIntervalMs As Integer = 5000
    Private Const FileCopyBufferBytes As Integer = 81920

    Private ReadOnly _fileLock As New Object()
    Private ReadOnly _fileWake As New SemaphoreSlim(0, 1)
    Private ReadOnly _fileRunGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _fileWaiters As New Dictionary(Of String, TaskCompletionSource(Of String))(StringComparer.Ordinal)
    Private ReadOnly _fileFailures As New Dictionary(Of String, FileFailureState)(StringComparer.Ordinal)

    Private _fileWelcomeSession As ExchangeControlSession
    Private _fileWelcomeCt As CancellationToken
    Private _fileLoop As Task
    Private _fileLoopCt As CancellationToken
    Private _fileTempSwept As Integer

    ''' <summary>Receives destination folder override for tests; production defaults to <see cref="ClipboardSettings.ReceivedFolder"/>.</summary>
    Friend Property FileInboxFolderProvider As Func(Of String) = AddressOf ClipboardSettings.ReceivedFolder

    Private NotInheritable Class FileFailureState
        Public Attempts As Integer
        Public RetryAfterMs As Long
    End Class

    ' ---------------------------------------------------------------------------------------------- features & role

    Private Shared Function FileFeaturesOffered(session As ExchangeControlSession) As Boolean
        If session Is Nothing Then Return False
        Dim features As IReadOnlyList(Of String) = session.Features
        Return features IsNot Nothing AndAlso
               features.Contains(ExchangeSealedNames.FeatureSealed) AndAlso
               features.Contains(ExchangeWire.FeatureFiles)
    End Function

    Private Function WantsFileInboxRole() As Boolean
        Dim inboxFacts As IExchangeFileInboxRoleFacts = TryCast(_ports.RoleFacts, IExchangeFileInboxRoleFacts)
        Return inboxFacts IsNot Nothing AndAlso inboxFacts.ReceivesFiles()
    End Function

    ''' <summary>True when this device wants `file-inbox`, the session offers `files`+`sealed` and already holds the directory,
    ''' yet this device's own directory record still lacks `file-inbox` (already-enrolled upgrade path).</summary>
    Friend Function IsFileInboxRoleDue(deviceId As String, Optional session As ExchangeControlSession = Nothing) As Boolean
        If String.IsNullOrEmpty(deviceId) OrElse session Is Nothing Then Return False
        If Not WantsFileInboxRole() Then Return False
        If Not FileFeaturesOffered(session) Then Return False
        If Not session.Model.HasSnapshot Then Return False
        For Each dev As ExchangeDeviceRecord In session.Model.Snapshot().Devices
            If String.Equals(dev.DeviceId, deviceId, StringComparison.Ordinal) Then
                Return dev.Roles Is Nothing OrElse Not dev.Roles.Contains(ExchangeWire.RoleFileInbox)
            End If
        Next
        Return False
    End Function

    ' ---------------------------------------------------------------------------------------------- welcome / stop / message

    Private Sub NoteFileInboxWelcome(session As ExchangeControlSession, ct As CancellationToken)
        SyncLock _gate
            _fileWelcomeSession = session
            _fileWelcomeCt = ct
        End SyncLock
        TryStartFileInboxLoop()
        SignalFileWake()
    End Sub

    Private Sub StopFileInboxLoop()
        SyncLock _gate
            _fileWelcomeSession = Nothing
            _fileWelcomeCt = CancellationToken.None
        End SyncLock
        WakeAllFileWaiters("")
    End Sub

    Private Sub DisposeFileInbox()
        StopFileInboxLoop()
        Try
            _fileWake.Dispose()
        Catch
        End Try
    End Sub

    Private Sub ForgetFileTransferState()
        SyncLock _fileLock
            _fileFailures.Clear()
        End SyncLock
        WakeAllFileWaiters("")
    End Sub

    Private Sub TryStartFileInboxLoop()
        Dim session As ExchangeControlSession
        Dim ct As CancellationToken
        SyncLock _gate
            If _disposed Then Return
            session = _fileWelcomeSession
            ct = _fileWelcomeCt
        End SyncLock
        If session Is Nothing OrElse ct.IsCancellationRequested Then Return
        If Not FileInboxLoopWanted(session) Then Return
        SyncLock _gate
            If _disposed OrElse Not ReferenceEquals(session, _session) Then Return
            If _fileLoop IsNot Nothing AndAlso Not _fileLoop.IsCompleted AndAlso _fileLoopCt.Equals(ct) Then Return
            _fileLoopCt = ct
            _fileLoop = Task.Run(Function() RunFileInboxLoopAsync(session, ct))
        End SyncLock
    End Sub

    Private Function FileInboxLoopWanted(session As ExchangeControlSession) As Boolean
        Return WantsFileInboxRole() AndAlso FileFeaturesOffered(session)
    End Function

    Private Function FilePassAllowed(session As ExchangeControlSession) As Boolean
        If _disposed OrElse session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then Return False
        SyncLock _gate
            If Not ReferenceEquals(session, _session) Then Return False
        End SyncLock
        If Not FileInboxLoopWanted(session) Then Return False
        Return session.Model.HasSnapshot AndAlso session.Sealed.HasOwnKey AndAlso session.Sealed.ServerSealed
    End Function

    Private Sub SignalFileWake()
        Try
            If Not _disposed Then _fileWake.Release()
        Catch ex As SemaphoreFullException
        Catch ex As ObjectDisposedException
        End Try
    End Sub

    Private Shared Function IsFileFrame(message As ExchangeEnvelope) As Boolean
        Return message IsNot Nothing AndAlso message.Type.StartsWith("file-", StringComparison.Ordinal)
    End Function

    Private Sub HandleFileMessage(session As ExchangeControlSession, message As ExchangeEnvelope)
        If message Is Nothing Then Return
        If message.Is(ExchangeEnvelopeTypes.FileArrived) Then
            If FileInboxLoopWanted(session) Then SignalFileWake()
            Return
        End If
        If message.Is(ExchangeEnvelopeTypes.FileStatus) Then
            Dim tid As String = message.Text("transferId")
            Dim stage As String = message.Text("stage")
            If String.IsNullOrEmpty(tid) Then Return
            If String.Equals(stage, ExchangeWire.FileStageDelivered, StringComparison.Ordinal) OrElse
               String.Equals(stage, ExchangeWire.FileStageCancelled, StringComparison.Ordinal) Then
                Dim tcs As TaskCompletionSource(Of String) = Nothing
                SyncLock _fileLock
                    If _fileWaiters.TryGetValue(tid, tcs) Then tcs.TrySetResult(stage)
                End SyncLock
            End If
        End If
    End Sub

    Private Sub WakeAllFileWaiters(stage As String)
        Dim list As New List(Of TaskCompletionSource(Of String))()
        SyncLock _fileLock
            list.AddRange(_fileWaiters.Values)
            _fileWaiters.Clear()
        End SyncLock
        For Each tcs As TaskCompletionSource(Of String) In list
            tcs.TrySetResult(stage)
        Next
    End Sub

    ' ---------------------------------------------------------------------------------------------- receiver loop

    Private Async Function RunFileInboxLoopAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        Try
            While Not ct.IsCancellationRequested AndAlso Not _disposed
                Try
                    Await RunFileInboxPassAsync(session, ct).ConfigureAwait(False)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException AndAlso Not TypeOf ex Is OutOfMemoryException
                    _ports.Log.Invoke("Exchange agent: a file inbox pass did not finish: " & ex.GetType().Name)
                End Try
                Await _fileWake.WaitAsync(FileTickMs, ct).ConfigureAwait(False)
            End While
        Catch ex As OperationCanceledException
        Catch ex As ObjectDisposedException
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Exchange agent: file inbox stopped on " & ex.GetType().Name)
        End Try
    End Function

    Private Async Function RunFileInboxPassAsync(session As ExchangeControlSession, ct As CancellationToken) As Task
        Await _fileRunGate.WaitAsync(ct).ConfigureAwait(False)
        Try
            If Not Await WaitForFileDirectoryAsync(session, ct).ConfigureAwait(False) Then Return
            If Not FilePassAllowed(session) Then Return

            Dim ownDeviceId As String = session.ConnectionOptions.Credentials.DeviceId
            Dim ownKey As ExchangeDeviceKey = KeyStore().TryLoad(ownDeviceId)
            If ownKey Is Nothing Then Return
            Try
                Dim since As Long = 0L
                For pass As Integer = 1 To FileMaxPasses
                    If ct.IsCancellationRequested OrElse Not FilePassAllowed(session) Then Return
                    Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileList(since),
                                                                               New String() {ExchangeEnvelopeTypes.FileQueue},
                                                                               FileRequestTimeoutMs, ct).ConfigureAwait(False)
                    If reply Is Nothing OrElse Not reply.Is(ExchangeEnvelopeTypes.FileQueue) Then Return
                    Dim records As IReadOnlyList(Of String) = reply.Records("records")
                    If records Is Nothing OrElse records.Count = 0 Then Return

                    Dim progessed As Boolean = False
                    Dim skipped As Long = 0L
                    For Each raw As String In records
                        Dim rec As FileQueueRecord = Nothing
                        If Not FileQueueRecord.TryParse(raw, rec) Then
                            skipped += 1L
                            Continue For
                        End If
                        Dim acked As Boolean = Await ProcessIncomingFileRecordAsync(session, ownDeviceId, ownKey, rec, ct).ConfigureAwait(False)
                        If acked Then
                            progessed = True
                        Else
                            skipped += 1L
                        End If
                    Next
                    If Not reply.Flag("more") OrElse Not progessed Then Return
                    since += skipped
                Next
            Finally
                ownKey.Dispose()
            End Try
        Finally
            _fileRunGate.Release()
        End Try
    End Function

    Private Async Function WaitForFileDirectoryAsync(session As ExchangeControlSession, ct As CancellationToken) As Task(Of Boolean)
        Dim deadline As Long = Environment.TickCount64 + 30000L
        While Not ct.IsCancellationRequested AndAlso Not _disposed
            If session.State <> ExchangeAgentState.Online Then Return False
            SyncLock _gate
                If Not ReferenceEquals(session, _session) Then Return False
            End SyncLock
            If session.Model.HasSnapshot Then Return True
            If Environment.TickCount64 >= deadline Then Return False
            Await Task.Delay(250, ct).ConfigureAwait(False)
        End While
        Return False
    End Function

    Private Async Function ProcessIncomingFileRecordAsync(session As ExchangeControlSession, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                                          rec As FileQueueRecord, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(rec.TransferId)
        Dim manifest As ExchangeFileManifest = Nothing
        Dim contentKey As Byte() = Nothing
        Try
            Dim boxOutcome As ExchangeFileBoxOpenOutcome = ExchangeFileTransfer.OpenBox(
                rec.TransferId, rec.SourceDeviceId, rec.BoxJson, ownDeviceId, ownKey,
                Function(devId) session.Sealed.TrustedKeyOf(devId), manifest, contentKey)

            Select Case boxOutcome
                Case ExchangeFileBoxOpenOutcome.NotForThisDevice,
                     ExchangeFileBoxOpenOutcome.UnknownVersion,
                     ExchangeFileBoxOpenOutcome.UntrustedFromKey,
                     ExchangeFileBoxOpenOutcome.KeyChanged
                    Return False
                Case ExchangeFileBoxOpenOutcome.Malformed,
                     ExchangeFileBoxOpenOutcome.TagFailed
                    ' DEVICE-EXCHANGE 1.36 item HX: on any failure discard everything, place nothing, and do not send `file-ack`.
                    NoteFileFailure(rec.TransferId, "box-" & boxOutcome.ToString())
                    Return False
                Case ExchangeFileBoxOpenOutcome.Opened
                    If manifest Is Nothing OrElse rec.Size <> ExchangeFileTransfer.SealedSizeFor(manifest.TotalClearBytes()) Then
                        NoteFileFailure(rec.TransferId, "size-mismatch")
                        Return False
                    End If
                    If IsFileBackedOff(rec.TransferId) Then Return False

                    Dim fetchedPath As String = Nothing
                    Dim fetchOutcome As FileFetchOutcome = FileFetchOutcome.Failed
                    Dim staged As Tuple(Of FileFetchOutcome, String) = Await FetchFileBytesAsync(session, rec.TransferId, rec.Size, ct).ConfigureAwait(False)
                    fetchOutcome = staged.Item1
                    fetchedPath = staged.Item2
                    If fetchOutcome = FileFetchOutcome.NotFound Then Return True
                    If fetchOutcome <> FileFetchOutcome.Fetched OrElse String.IsNullOrEmpty(fetchedPath) Then
                        NoteFileFailure(rec.TransferId, "fetch-" & fetchOutcome.ToString())
                        Return False
                    End If

                    Dim workDir As String = Path.Combine(FileTempFolder(), Guid.NewGuid().ToString("N"))
                    Dim tempFiles As List(Of String) = Nothing
                    Try
                        Dim openOutcome As ExchangeFileOpenOutcome
                        Using src As New FileStream(fetchedPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileCopyBufferBytes, FileOptions.SequentialScan)
                            openOutcome = ExchangeFileTransfer.OpenSegmentsToTempFiles(src, rec.Size, manifest, contentKey, workDir, tempFiles)
                        End Using
                        If openOutcome <> ExchangeFileOpenOutcome.Opened Then
                            ' DEVICE-EXCHANGE 1.36 item HX: surface sealed-failed / never send file-ack on verification failure.
                            NoteFileFailure(rec.TransferId, "sealed-failed-" & openOutcome.ToString())
                            Return False
                        End If

                        Dim destFolder As String = FileInboxFolderProvider.Invoke()
                        Dim placed As IReadOnlyList(Of String) = FileInboxReceiver.PlaceVerifiedFiles(destFolder, manifest, tempFiles)
                        ClearFileFailure(rec.TransferId)
                        Dim acked As Boolean = Await AckFileAsync(session, rec.TransferId, ct).ConfigureAwait(False)
                        _ports.Log.Invoke("Exchange agent: file " & tag & " received (" & placed.Count.ToString(CultureInfo.InvariantCulture) & " file(s))")
                        Dim sourceName As String = ResolveDeviceDisplayName(session, rec.SourceDeviceId)
                        Dim receivedArgs As New ExchangeFilesReceivedEventArgs(rec.TransferId, rec.SourceDeviceId, sourceName, placed, destFolder)
                        Try
                            RaiseEvent FilesReceived(Me, receivedArgs)
                            _ports.OnFilesReceived?.Invoke(Me, receivedArgs)
                        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
                            _ports.Log.Invoke("Exchange agent: file received handler failed (" & ex.GetType().Name & ")")
                        End Try
                        Return acked
                    Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                        NoteFileFailure(rec.TransferId, "deposit-" & ex.GetType().Name)
                        Return False
                    Finally
                        ExchangeFileTransfer.DeleteTempFiles(tempFiles)
                        DeleteTempDirectory(workDir)
                        DeleteFileTemp(fetchedPath)
                    End Try
                Case Else
                    Return False
            End Select
        Finally
            If contentKey IsNot Nothing Then Array.Clear(contentKey, 0, contentKey.Length)
        End Try
    End Function

    Private Async Function AckFileAsync(session As ExchangeControlSession, transferId As String, ct As CancellationToken) As Task(Of Boolean)
        Dim tag As String = ExchangeIds.ForLog(transferId)
        Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileAck(transferId),
                                                                   New String() {ExchangeEnvelopeTypes.FileOk},
                                                                   FileRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then
            _ports.Log.Invoke("Exchange agent: file-ack " & tag & " not answered")
            Return False
        End If
        If reply.Is(ExchangeEnvelopeTypes.FileOk) Then Return True
        Dim why As String = reply.Text("reason")
        If String.Equals(why, "not-found", StringComparison.Ordinal) Then Return True
        _ports.Log.Invoke("Exchange agent: file-ack " & tag & " refused: " & If(why, "unknown"))
        Return False
    End Function

    ' ---------------------------------------------------------------------------------------------- data stream fetch

    Private Enum FileFetchOutcome
        Fetched = 0
        NotFound = 1
        Failed = 2
    End Enum

    Private Async Function FetchFileBytesAsync(session As ExchangeControlSession, transferId As String, expectedSize As Long,
                                               ct As CancellationToken) As Task(Of Tuple(Of FileFetchOutcome, String))
        Dim options As ExchangeControlOptions = session.ConnectionOptions
        Dim dataStream As ExchangeOpenResult = Await ExchangeSessions.HelloAsync(options.Transport, options.Server, options.Pin, options.Credentials,
                                                                                 options.ProductVersion, 0, ct).ConfigureAwait(False)
        Dim tempPath As String = Nothing
        Try
            If Not dataStream.IsConnected Then Return Tuple.Create(FileFetchOutcome.Failed, CType(Nothing, String))
            Await dataStream.Writer.WriteAsync(ExchangeMessages.FileGet(transferId), ct).ConfigureAwait(False)
            Dim reply As ExchangeEnvelope = Await ReadFileReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)
            If reply.Is(ExchangeEnvelopeTypes.Refused) Then
                Dim notFound As Boolean = String.Equals(reply.Text("reason"), "not-found", StringComparison.Ordinal)
                Return Tuple.Create(If(notFound, FileFetchOutcome.NotFound, FileFetchOutcome.Failed), CType(Nothing, String))
            End If
            If Not reply.Is(ExchangeEnvelopeTypes.FileData) OrElse
               Not String.Equals(reply.Text("transferId"), transferId, StringComparison.Ordinal) OrElse
               reply.Number("size") <> expectedSize Then
                Return Tuple.Create(FileFetchOutcome.Failed, CType(Nothing, String))
            End If
            tempPath = Path.Combine(FileTempFolder(), Guid.NewGuid().ToString("N") & ".fmsfile")
            If Not Await CopyFileExactAsync(dataStream.Stream, tempPath, expectedSize, ct).ConfigureAwait(False) Then
                Return Tuple.Create(FileFetchOutcome.Failed, CType(Nothing, String))
            End If
            Dim staged As String = tempPath
            tempPath = Nothing
            Return Tuple.Create(FileFetchOutcome.Fetched, staged)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
            Return Tuple.Create(FileFetchOutcome.Failed, CType(Nothing, String))
        Finally
            dataStream.Dispose()
            If tempPath IsNot Nothing Then DeleteFileTemp(tempPath)
        End Try
    End Function

    Private Shared Async Function ReadFileReplyAsync(reader As ExchangeFrameReader, ct As CancellationToken) As Task(Of ExchangeEnvelope)
        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            linked.CancelAfter(FileIdleMs)
            Return Await ExchangeSessions.ReadKnownAsync(reader, linked.Token).ConfigureAwait(False)
        End Using
    End Function

    Private Shared Async Function CopyFileExactAsync(source As Stream, path As String, size As Long, ct As CancellationToken) As Task(Of Boolean)
        Dim buffer(FileCopyBufferBytes - 1) As Byte
        Dim remaining As Long = size
        Using target As New FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, FileCopyBufferBytes, True)
            Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                While remaining > 0L
                    linked.CancelAfter(FileIdleMs)
                    Dim got As Integer = Await source.ReadAsync(buffer, 0, CInt(Math.Min(remaining, CLng(buffer.Length))), linked.Token).ConfigureAwait(False)
                    If got <= 0 Then Return False
                    Await target.WriteAsync(buffer, 0, got, ct).ConfigureAwait(False)
                    remaining -= CLng(got)
                End While
            End Using
            Await target.FlushAsync(ct).ConfigureAwait(False)
        End Using
        Return True
    End Function

    ' ---------------------------------------------------------------------------------------------- sender operations (CLI)

    ''' <summary>Seals and uploads <paramref name="filePaths"/> to <paramref name="targetDeviceId"/> on a fresh data stream,
    ''' optionally waiting for delivery (`delivered`, `cancelled`, or timeout).</summary>
    Public Async Function SendFilesAsync(targetDeviceId As String, filePaths As IReadOnlyList(Of String),
                                         waitForDelivery As Boolean, timeoutSeconds As Integer, ct As CancellationToken) As Task(Of ExchangeFileSendResult)
        Dim session As ExchangeControlSession = CurrentOnlineSession()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Offline)
        End If
        If Not FileFeaturesOffered(session) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.UnsupportedByServer)
        End If
        If filePaths Is Nothing OrElse filePaths.Count < 1 OrElse filePaths.Count > ExchangeWire.MaxFileTransferFiles Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Protocol, refusalReason:="bad-message")
        End If

        Dim ownDeviceId As String = session.ConnectionOptions.Credentials.DeviceId
        If String.Equals(targetDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TargetNotEligible, refusalReason:="no-receiver")
        End If
        Dim targetRec As ExchangeDeviceRecord = FindDirectoryDevice(session, targetDeviceId)
        Dim trustedKem As String = session.Sealed.TrustedKeyOf(targetDeviceId)
        If targetRec Is Nothing OrElse targetRec.Roles Is Nothing OrElse
           Not targetRec.Roles.Contains(ExchangeWire.RoleFileInbox) OrElse
           Not targetRec.HasCapability(ExchangeSealedNames.CapabilityE2e) OrElse
           String.IsNullOrEmpty(trustedKem) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TargetNotEligible, refusal:=ExchangeRefusal.NoReceiver, refusalReason:="no-receiver")
        End If

        Dim ownKey As ExchangeDeviceKey = KeyStore().TryLoad(ownDeviceId)
        If ownKey Is Nothing Then Return New ExchangeFileSendResult(ExchangeFileSendOutcome.MissingOwnKey)

        Dim transferId As String = ExchangeIds.NewId()
        Dim waiterTcs As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
        If waitForDelivery Then
            SyncLock _fileLock
                _fileWaiters(transferId) = waiterTcs
            End SyncLock
        End If

        Dim contentKey As Byte() = Nothing
        Dim streams As New List(Of Stream)(filePaths.Count)
        Try
            Dim manifest As ExchangeFileManifest = Nothing
            Dim clearTotal As Long = 0L
            Try
                manifest = BuildFileManifest(transferId, filePaths, streams, clearTotal)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return New ExchangeFileSendResult(ExchangeFileSendOutcome.IOFailed)
            End Try

            Dim sealedSize As Long = ExchangeFileTransfer.SealedSizeFor(clearTotal)
            If sealedSize > session.FileBytes Then
                Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TooLarge, refusal:=ExchangeRefusal.LimitReached, refusalReason:="limit-reached",
                                                  fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
            End If

            Dim boxJson As String = ExchangeFileTransfer.SealBox(transferId, manifest, ownDeviceId, ownKey, targetDeviceId, trustedKem, includeSelf:=True, contentKey)
            If String.IsNullOrEmpty(boxJson) OrElse contentKey Is Nothing Then
                Return New ExchangeFileSendResult(ExchangeFileSendOutcome.MissingOwnKey)
            End If

            Dim options As ExchangeControlOptions = session.ConnectionOptions
            Dim dataStream As ExchangeOpenResult = Nothing
            Try
                dataStream = Await ExchangeSessions.HelloAsync(options.Transport, options.Server, options.Pin, options.Credentials,
                                                               options.ProductVersion, 0, ct).ConfigureAwait(False)
                If Not dataStream.IsConnected Then
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Offline)
                End If
                Await dataStream.Writer.WriteAsync(ExchangeMessages.FilePut(transferId, targetDeviceId, sealedSize, boxJson), ct).ConfigureAwait(False)
                Dim ready As ExchangeEnvelope = Await ReadFileReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)
                If ready.Is(ExchangeEnvelopeTypes.Refused) Then
                    Dim reasonText As String = ready.Text("reason")
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Refused, transferId:=transferId,
                                                      refusal:=ExchangeRefusals.Parse(reasonText), refusalReason:=reasonText,
                                                      fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                End If
                If Not ready.Is(ExchangeEnvelopeTypes.FileReady) Then
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Protocol, transferId:=transferId)
                End If

                Using reg As CancellationTokenRegistration = ct.Register(Sub() dataStream.Dispose())
                    Await Task.Run(Sub()
                                       ExchangeFileTransfer.SealFilesStream(streams, dataStream.Stream, contentKey)
                                       dataStream.Stream.Flush()
                                   End Sub, ct).ConfigureAwait(False)
                End Using

                Dim stored As ExchangeEnvelope = Await ReadFileReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)
                If stored.Is(ExchangeEnvelopeTypes.Refused) Then
                    Dim reasonText As String = stored.Text("reason")
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Refused, transferId:=transferId,
                                                      refusal:=ExchangeRefusals.Parse(reasonText), refusalReason:=reasonText,
                                                      fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                End If
                If Not stored.Is(ExchangeEnvelopeTypes.FileStored) Then
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Protocol, transferId:=transferId)
                End If

                Dim storedAt As String = stored.Text("storedAt")
                _ports.Log.Invoke("Exchange agent: file " & ExchangeIds.ForLog(transferId) & " stored (" & manifest.Files.Count.ToString(CultureInfo.InvariantCulture) & " file(s))")

                If Not waitForDelivery Then
                    Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Stored, transferId:=transferId, storedAt:=storedAt,
                                                      fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                End If

                Dim finalStage As String = Await WaitForFileDeliveryAsync(session, transferId, waiterTcs, timeoutSeconds, ct).ConfigureAwait(False)
                Select Case finalStage
                    Case ExchangeWire.FileStageDelivered
                        Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Delivered, transferId:=transferId, storedAt:=storedAt,
                                                          fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                    Case ExchangeWire.FileStageCancelled
                        Return New ExchangeFileSendResult(ExchangeFileSendOutcome.CancelledByReceiverOrSender, transferId:=transferId, storedAt:=storedAt,
                                                          fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                    Case Else
                        Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TimedOutWaiting, transferId:=transferId, storedAt:=storedAt,
                                                          fileCount:=manifest.Files.Count, clearBytes:=clearTotal, sealedBytes:=sealedSize)
                End Select
            Catch ex As OperationCanceledException
                Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TimedOutWaiting, transferId:=transferId)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                Return New ExchangeFileSendResult(ExchangeFileSendOutcome.IOFailed, transferId:=transferId)
            Finally
                dataStream?.Dispose()
            End Try
        Finally
            If waitForDelivery Then
                SyncLock _fileLock
                    _fileWaiters.Remove(transferId)
                End SyncLock
            End If
            If contentKey IsNot Nothing Then Array.Clear(contentKey, 0, contentKey.Length)
            For Each s As Stream In streams
                Try : s.Dispose() : Catch : End Try
            Next
            ownKey.Dispose()
        End Try
    End Function

    Private Async Function WaitForFileDeliveryAsync(session As ExchangeControlSession, transferId As String,
                                                    waiterTcs As TaskCompletionSource(Of String),
                                                    timeoutSeconds As Integer, ct As CancellationToken) As Task(Of String)
        Dim boundMs As Long = CLng(Math.Max(1, timeoutSeconds)) * 1000L
        Dim deadlineMs As Long = Environment.TickCount64 + boundMs
        While Not ct.IsCancellationRequested
            If waiterTcs.Task.IsCompleted Then
                Return Await waiterTcs.Task.ConfigureAwait(False)
            End If
            Dim remainingMs As Long = deadlineMs - Environment.TickCount64
            If remainingMs <= 0L Then Return ""
            Dim stepMs As Integer = CInt(Math.Min(CLng(FileStatePollIntervalMs), remainingMs))
            Dim delayTask As Task = Task.Delay(stepMs, ct)
            Dim finished As Task = Await Task.WhenAny(waiterTcs.Task, delayTask).ConfigureAwait(False)
            If ReferenceEquals(finished, waiterTcs.Task) Then
                Return Await waiterTcs.Task.ConfigureAwait(False)
            End If
            Dim polledStage As String = Await QuerySingleFileStageAsync(session, transferId, ct).ConfigureAwait(False)
            If String.Equals(polledStage, ExchangeWire.FileStageDelivered, StringComparison.Ordinal) OrElse
               String.Equals(polledStage, ExchangeWire.FileStageCancelled, StringComparison.Ordinal) Then
                Return polledStage
            End If
        End While
        Return ""
    End Function

    Private Shared Async Function QuerySingleFileStageAsync(session As ExchangeControlSession, transferId As String, ct As CancellationToken) As Task(Of String)
        Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileState(New String() {transferId}),
                                                                   New String() {ExchangeEnvelopeTypes.FileStates},
                                                                   FileRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing OrElse Not reply.Is(ExchangeEnvelopeTypes.FileStates) Then Return ""
        For Each raw As String In reply.Records("records")
            Try
                Using doc As JsonDocument = JsonDocument.Parse(raw)
                    Dim root As JsonElement = doc.RootElement
                    Dim tidEl As JsonElement = Nothing
                    Dim stEl As JsonElement = Nothing
                    If root.TryGetProperty("transferId", tidEl) AndAlso tidEl.ValueKind = JsonValueKind.String AndAlso
                       String.Equals(tidEl.GetString(), transferId, StringComparison.Ordinal) AndAlso
                       root.TryGetProperty("stage", stEl) AndAlso stEl.ValueKind = JsonValueKind.String Then
                        Return If(stEl.GetString(), "")
                    End If
                End Using
            Catch ex As JsonException
            End Try
        Next
        Return ""
    End Function

    Public Async Function ListOutgoingFilesAsync(includeCompleted As Boolean, ct As CancellationToken) As Task(Of ExchangeFileQueueResult)
        Dim session As ExchangeControlSession = CurrentOnlineSession()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeFileQueueResult(False, failureCode:="offline")
        End If
        If Not FileFeaturesOffered(session) Then
            Return New ExchangeFileQueueResult(False, failureCode:="unsupported")
        End If

        Dim ownDeviceId As String = session.ConnectionOptions.Credentials.DeviceId
        Dim ownKey As ExchangeDeviceKey = KeyStore().TryLoad(ownDeviceId)
        Dim entries As New List(Of ExchangeFileOutgoingEntry)()
        Try
            Dim since As Long = 0L
            For pass As Integer = 1 To FileMaxPasses
                Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileOutgoing(since),
                                                                           New String() {ExchangeEnvelopeTypes.FileOutgoingList},
                                                                           FileRequestTimeoutMs, ct).ConfigureAwait(False)
                If reply Is Nothing Then Return New ExchangeFileQueueResult(False, failureCode:="offline")
                If reply.Is(ExchangeEnvelopeTypes.Refused) Then
                    Return New ExchangeFileQueueResult(False, failureCode:="refused", refusalReason:=reply.Text("reason"))
                End If
                If Not reply.Is(ExchangeEnvelopeTypes.FileOutgoingList) Then
                    Return New ExchangeFileQueueResult(False, failureCode:="protocol")
                End If
                Dim records As IReadOnlyList(Of String) = reply.Records("records")
                If records Is Nothing OrElse records.Count = 0 Then Exit For

                For Each raw As String In records
                    Dim rec As FileOutgoingRecord = Nothing
                    If Not FileOutgoingRecord.TryParse(raw, rec) Then Continue For
                    since += 1L
                    If Not includeCompleted AndAlso Not String.Equals(rec.Stage, ExchangeWire.FileStageStored, StringComparison.Ordinal) Then
                        Continue For
                    End If
                    Dim names As IReadOnlyList(Of String) = Array.Empty(Of String)()
                    Dim clearTotal As Long = 0L
                    Dim readable As Boolean = False
                    Dim manifest As ExchangeFileManifest = Nothing
                    If ownKey IsNot Nothing AndAlso Not String.IsNullOrEmpty(rec.BoxJson) AndAlso
                       ExchangeFileTransfer.OpenOwnBox(rec.TransferId, rec.BoxJson, ownDeviceId, ownKey, manifest) Then
                        readable = True
                        clearTotal = manifest.TotalClearBytes()
                        names = manifest.Files.Select(Function(f) f.Name).ToArray()
                    End If
                    Dim targetName As String = ResolveDeviceDisplayName(session, rec.TargetDeviceId)
                    entries.Add(New ExchangeFileOutgoingEntry(rec.TransferId, rec.TargetDeviceId, targetName, rec.Stage,
                                                              rec.Size, rec.StoredAt, rec.UpdatedAt, rec.ExpiresAt,
                                                              names, clearTotal, readable))
                Next
                If Not reply.Flag("more") Then Exit For
            Next
            Return New ExchangeFileQueueResult(True, entries:=entries)
        Finally
            ownKey?.Dispose()
        End Try
    End Function

    Public Async Function CancelOutgoingFileAsync(transferId As String, ct As CancellationToken) As Task(Of ExchangeFileCancelResult)
        Dim session As ExchangeControlSession = CurrentOnlineSession()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeFileCancelResult(False, transferId, failureCode:="offline")
        End If
        If Not FileFeaturesOffered(session) Then
            Return New ExchangeFileCancelResult(False, transferId, failureCode:="unsupported")
        End If
        Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileCancel(transferId),
                                                                   New String() {ExchangeEnvelopeTypes.FileOk},
                                                                   FileRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return New ExchangeFileCancelResult(False, transferId, failureCode:="offline")
        If reply.Is(ExchangeEnvelopeTypes.Refused) Then
            Return New ExchangeFileCancelResult(False, transferId, failureCode:="refused", refusalReason:=reply.Text("reason"))
        End If
        If Not reply.Is(ExchangeEnvelopeTypes.FileOk) Then
            Return New ExchangeFileCancelResult(False, transferId, failureCode:="protocol")
        End If
        Return New ExchangeFileCancelResult(True, transferId)
    End Function

    ' ---------------------------------------------------------------------------------------------- small helpers

    Private Function CurrentOnlineSession() As ExchangeControlSession
        Dim session As ExchangeControlSession
        SyncLock _gate
            session = _session
        End SyncLock
        If _disposed OrElse session Is Nothing OrElse session.State <> ExchangeAgentState.Online Then Return Nothing
        Return session
    End Function

    Private Shared Function FindDirectoryDevice(session As ExchangeControlSession, deviceId As String) As ExchangeDeviceRecord
        For Each d As ExchangeDeviceRecord In session.Model.Snapshot().Devices
            If String.Equals(d.DeviceId, deviceId, StringComparison.Ordinal) Then Return d
        Next
        Return Nothing
    End Function

    Private Shared Function ResolveDeviceDisplayName(session As ExchangeControlSession, deviceId As String) As String
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then Return ""
        Dim rec As ExchangeDeviceRecord = FindDirectoryDevice(session, deviceId)
        Return If(rec Is Nothing, "", rec.DeviceName)
    End Function

    Private Shared Function BuildFileManifest(transferId As String, filePaths As IReadOnlyList(Of String),
                                              streams As List(Of Stream), ByRef clearTotal As Long) As ExchangeFileManifest
        Dim entries As New List(Of ExchangeFileManifestEntry)(filePaths.Count)
        clearTotal = 0L
        For Each pathText As String In filePaths
            Dim fs As New FileStream(pathText, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, FileCopyBufferBytes, FileOptions.SequentialScan)
            streams.Add(fs)
            Dim size As Long = fs.Length
            clearTotal += size
            Dim hashHex As String
            Using sha As SHA256 = SHA256.Create()
                hashHex = ExchangeClipboardSeal.Hex(sha.ComputeHash(fs))
            End Using
            fs.Position = 0L
            Dim safeName As String = Path.GetFileName(pathText)
            entries.Add(New ExchangeFileManifestEntry(safeName, size, hashHex, ExchangeFileTransfer.MimeTypeForPath(pathText)))
        Next
        Return New ExchangeFileManifest(ExchangeFileManifest.CurrentFormatVersion, transferId,
                                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), entries)
    End Function

    Private Function IsFileBackedOff(transferId As String) As Boolean
        SyncLock _fileLock
            Dim st As FileFailureState = Nothing
            If Not _fileFailures.TryGetValue(transferId, st) Then Return False
            Return Environment.TickCount64 < st.RetryAfterMs
        End SyncLock
    End Function

    Private Sub NoteFileFailure(transferId As String, what As String)
        Dim attempts As Integer
        SyncLock _fileLock
            Dim st As FileFailureState = Nothing
            If Not _fileFailures.TryGetValue(transferId, st) Then
                st = New FileFailureState()
                _fileFailures(transferId) = st
            End If
            st.Attempts += 1
            attempts = st.Attempts
            Dim delayMs As Long = Math.Min(6L * 3600L * 1000L, 60000L * CLng(Math.Pow(2, Math.Min(8, attempts))))
            st.RetryAfterMs = Environment.TickCount64 + delayMs
        End SyncLock
        _ports.Log.Invoke("Exchange agent: file " & ExchangeIds.ForLog(transferId) & " " & what & " (attempt " & attempts.ToString(CultureInfo.InvariantCulture) & ")")
    End Sub

    Private Sub ClearFileFailure(transferId As String)
        SyncLock _fileLock
            _fileFailures.Remove(transferId)
        End SyncLock
    End Sub

    Private Function FileTempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "FastMediaSorter-files")
        Directory.CreateDirectory(folder)
        If Interlocked.Exchange(_fileTempSwept, 1) = 0 Then SweepFileTemp(folder)
        Return folder
    End Function

    Private Shared Sub SweepFileTemp(folder As String)
        Try
            Dim limit As DateTime = DateTime.UtcNow.AddDays(-1)
            For Each stale As String In Directory.EnumerateFiles(folder, "*.fmsfile")
                If File.GetLastWriteTimeUtc(stale) < limit Then DeleteFileTemp(stale)
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    Private Shared Sub DeleteFileTemp(path As String)
        Try
            If Not String.IsNullOrEmpty(path) AndAlso File.Exists(path) Then File.Delete(path)
        Catch
        End Try
    End Sub

    Private Shared Sub DeleteTempDirectory(folder As String)
        Try
            If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch
        End Try
    End Sub

    Private NotInheritable Class FileQueueRecord

        Public ReadOnly TransferId As String
        Public ReadOnly SourceDeviceId As String
        Public ReadOnly Size As Long
        Public ReadOnly BoxJson As String

        Private Sub New(transferId As String, sourceDeviceId As String, size As Long, boxJson As String)
            Me.TransferId = transferId
            Me.SourceDeviceId = sourceDeviceId
            Me.Size = size
            Me.BoxJson = boxJson
        End Sub

        Public Shared Function TryParse(raw As String, ByRef record As FileQueueRecord) As Boolean
            record = Nothing
            If String.IsNullOrEmpty(raw) Then Return False
            Try
                Using doc As JsonDocument = JsonDocument.Parse(raw)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Return False
                    Dim tidEl As JsonElement = Nothing
                    Dim srcEl As JsonElement = Nothing
                    Dim sizeEl As JsonElement = Nothing
                    Dim boxEl As JsonElement = Nothing
                    Dim sizeVal As Long
                    If Not root.TryGetProperty("transferId", tidEl) OrElse tidEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("sourceDeviceId", srcEl) OrElse srcEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("size", sizeEl) OrElse sizeEl.ValueKind <> JsonValueKind.Number OrElse Not sizeEl.TryGetInt64(sizeVal) OrElse sizeVal < 0L Then Return False
                    If Not root.TryGetProperty("box", boxEl) OrElse boxEl.ValueKind <> JsonValueKind.Object Then Return False
                    record = New FileQueueRecord(tidEl.GetString(), srcEl.GetString(), sizeVal, boxEl.GetRawText())
                    Return True
                End Using
            Catch ex As JsonException
                Return False
            End Try
        End Function

    End Class

    Private NotInheritable Class FileOutgoingRecord

        Public ReadOnly TransferId As String
        Public ReadOnly TargetDeviceId As String
        Public ReadOnly Stage As String
        Public ReadOnly Size As Long
        Public ReadOnly StoredAt As String
        Public ReadOnly UpdatedAt As String
        Public ReadOnly ExpiresAt As String
        Public ReadOnly BoxJson As String

        Private Sub New(transferId As String, targetDeviceId As String, stage As String, size As Long,
                        storedAt As String, updatedAt As String, expiresAt As String, boxJson As String)
            Me.TransferId = transferId
            Me.TargetDeviceId = targetDeviceId
            Me.Stage = stage
            Me.Size = size
            Me.StoredAt = storedAt
            Me.UpdatedAt = updatedAt
            Me.ExpiresAt = expiresAt
            Me.BoxJson = boxJson
        End Sub

        Public Shared Function TryParse(raw As String, ByRef record As FileOutgoingRecord) As Boolean
            record = Nothing
            If String.IsNullOrEmpty(raw) Then Return False
            Try
                Using doc As JsonDocument = JsonDocument.Parse(raw)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Return False
                    Dim tidEl As JsonElement = Nothing
                    Dim tgtEl As JsonElement = Nothing
                    Dim stgEl As JsonElement = Nothing
                    Dim sizeEl As JsonElement = Nothing
                    Dim sizeVal As Long
                    If Not root.TryGetProperty("transferId", tidEl) OrElse tidEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("targetDeviceId", tgtEl) OrElse tgtEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("stage", stgEl) OrElse stgEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("size", sizeEl) OrElse sizeEl.ValueKind <> JsonValueKind.Number OrElse Not sizeEl.TryGetInt64(sizeVal) OrElse sizeVal < 0L Then Return False
                    Dim storedAt As String = ReadJsonText(root, "storedAt")
                    Dim updatedAt As String = ReadJsonText(root, "updatedAt")
                    Dim expiresAt As String = ReadJsonText(root, "expiresAt")
                    Dim boxEl As JsonElement = Nothing
                    Dim boxJson As String = ""
                    If root.TryGetProperty("box", boxEl) AndAlso boxEl.ValueKind = JsonValueKind.Object Then
                        boxJson = boxEl.GetRawText()
                    End If
                    record = New FileOutgoingRecord(tidEl.GetString(), tgtEl.GetString(), stgEl.GetString(), sizeVal, storedAt, updatedAt, expiresAt, boxJson)
                    Return True
                End Using
            Catch ex As JsonException
                Return False
            End Try
        End Function

        Private Shared Function ReadJsonText(root As JsonElement, name As String) As String
            Dim el As JsonElement = Nothing
            If root.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.String Then Return If(el.GetString(), "")
            Return ""
        End Function

    End Class

End Class
#End If
