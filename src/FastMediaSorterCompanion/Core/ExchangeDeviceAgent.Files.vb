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
    Private Const FileTickMs As Integer = 60000
    Private Const FileMaxPasses As Integer = 8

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

    ''' <summary>Optional override of the staging/resume folder for tests; production uses %TEMP%\FastMediaSorter-files.</summary>
    Friend Property FileTempFolderProvider As Func(Of String) = Nothing

    Private NotInheritable Class FileFailureState
        Public Attempts As Integer
        Public RetryAfterMs As Long
    End Class

    ''' <summary>Privacy-safe local staging checkpoint for DEVICE-EXCHANGE 1.45 items JC/JD.
    ''' Stores only sealed size, aligned border offset, source device id, and SHA-256 digests of the canonical
    ''' manifest and content key CK - never raw CK, clear file names, or raw transferId on disk.</summary>
    Friend NotInheritable Class FileResumeCheckpoint
        Public ReadOnly Size As Long
        Public ReadOnly Offset As Long
        Public ReadOnly SourceDeviceId As String
        Public ReadOnly ManifestSha256 As String
        Public ReadOnly ContentKeySha256 As String

        Public Sub New(size As Long, offset As Long, sourceDeviceId As String, manifestSha256 As String, contentKeySha256 As String)
            Me.Size = size
            Me.Offset = offset
            Me.SourceDeviceId = If(sourceDeviceId, "")
            Me.ManifestSha256 = If(manifestSha256, "")
            Me.ContentKeySha256 = If(contentKeySha256, "")
        End Sub

        Public Function Matches(expectedSize As Long, expectedSourceDeviceId As String,
                                expectedManifestSha256 As String, expectedContentKeySha256 As String) As Boolean
            If Size <> expectedSize Then Return False
            If Not ExchangeFileTransfer.IsValidResumeOffset(Offset, expectedSize) Then Return False
            If Not String.Equals(SourceDeviceId, expectedSourceDeviceId, StringComparison.Ordinal) Then Return False
            Return FixedEqualsText(ManifestSha256, expectedManifestSha256) AndAlso
                   FixedEqualsText(ContentKeySha256, expectedContentKeySha256)
        End Function

        Public Shared Function TryLoad(checkpointPath As String, stagedPath As String, ByRef checkpoint As FileResumeCheckpoint) As Boolean
            checkpoint = Nothing
            If String.IsNullOrEmpty(checkpointPath) OrElse String.IsNullOrEmpty(stagedPath) Then Return False
            If Not File.Exists(checkpointPath) OrElse Not File.Exists(stagedPath) Then Return False
            Try
                Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllBytes(checkpointPath))
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Return False
                    Dim sizeEl, offsetEl, srcEl, manEl, ckEl As JsonElement
                    Dim sizeVal, offsetVal As Long
                    If Not root.TryGetProperty("size", sizeEl) OrElse sizeEl.ValueKind <> JsonValueKind.Number OrElse Not sizeEl.TryGetInt64(sizeVal) OrElse sizeVal <= 0L Then Return False
                    If Not root.TryGetProperty("offset", offsetEl) OrElse offsetEl.ValueKind <> JsonValueKind.Number OrElse Not offsetEl.TryGetInt64(offsetVal) Then Return False
                    If Not ExchangeFileTransfer.IsValidResumeOffset(offsetVal, sizeVal) Then Return False
                    If Not root.TryGetProperty("sourceDeviceId", srcEl) OrElse srcEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("manifestSha256", manEl) OrElse manEl.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("contentKeySha256", ckEl) OrElse ckEl.ValueKind <> JsonValueKind.String Then Return False
                    Dim srcId As String = srcEl.GetString()
                    Dim manHex As String = manEl.GetString()
                    Dim ckHex As String = ckEl.GetString()
                    If String.IsNullOrEmpty(srcId) OrElse
                       Not ExchangeFileTransfer.IsValidSha256Hex(manHex) OrElse
                       Not ExchangeFileTransfer.IsValidSha256Hex(ckHex) Then Return False
                    Dim info As New FileInfo(stagedPath)
                    If info.Length < offsetVal Then Return False
                    checkpoint = New FileResumeCheckpoint(sizeVal, offsetVal, srcId, manHex, ckHex)
                    Return True
                End Using
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
                Return False
            End Try
        End Function

        Public Sub Save(checkpointPath As String)
            Dim folder As String = Path.GetDirectoryName(checkpointPath)
            If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
            Dim w As New ExchangeJsonWriter()
            Try
                w.BeginObject()
                w.Name("size") : w.Number(Size)
                w.Name("offset") : w.Number(Offset)
                w.Name("sourceDeviceId") : w.Text(SourceDeviceId)
                w.Name("manifestSha256") : w.Text(ManifestSha256)
                w.Name("contentKeySha256") : w.Text(ContentKeySha256)
                w.EndObject()
                Sza.AtomicFile.AtomicFile.WriteAllBytes(checkpointPath, w.ToArray())
            Finally
                w.Clear()
            End Try
        End Sub
    End Class

    Private Shared Function FixedEqualsText(left As String, right As String) As Boolean
        If left Is Nothing OrElse right Is Nothing Then Return False
        Dim a As Byte() = Encoding.UTF8.GetBytes(left)
        Dim b As Byte() = Encoding.UTF8.GetBytes(right)
        Return CryptographicOperations.FixedTimeEquals(a, b)
    End Function

    Friend Shared Function ManifestDigestHex(manifest As ExchangeFileManifest) As String
        Return ExchangeFileTransfer.Sha256Hex(ExchangeFileTransfer.SerializeManifest(manifest))
    End Function

    ' ---------------------------------------------------------------------------------------------- features & role

    Private Function WantsFileInboxRole() As Boolean
        Dim inboxFacts As IExchangeFileInboxRoleFacts = TryCast(_ports.RoleFacts, IExchangeFileInboxRoleFacts)
        Return inboxFacts IsNot Nothing AndAlso inboxFacts.ReceivesFiles()
    End Function

    ''' <summary>True when this device wants `file-inbox`, the session offers `files`+`sealed` and already holds the directory,
    ''' yet this device's own directory record still lacks `file-inbox` (already-enrolled upgrade path).</summary>
    Friend Function IsFileInboxRoleDue(deviceId As String, Optional session As ExchangeControlSession = Nothing) As Boolean
        If String.IsNullOrEmpty(deviceId) OrElse session Is Nothing Then Return False
        If Not WantsFileInboxRole() Then Return False
        If Not ExchangeFileSender.FeaturesOffered(session) Then Return False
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
        ClearAllResumeCheckpoints()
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
        Return WantsFileInboxRole() AndAlso ExchangeFileSender.FeaturesOffered(session)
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
                Function(devId) session.Sealed.ManualTrustedKeyOf(devId), manifest, contentKey)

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

                    Dim fetchResult As FileFetchResult = Await FetchFileBytesAsync(session, ownDeviceId, ownKey, rec.TransferId, rec.SourceDeviceId, rec.Size, manifest, contentKey, ct).ConfigureAwait(False)
                    If fetchResult.Outcome = FileFetchOutcome.NotFound Then Return True
                    If fetchResult.Outcome <> FileFetchOutcome.Fetched OrElse String.IsNullOrEmpty(fetchResult.StagedPath) Then
                        NoteFileFailure(rec.TransferId, "fetch-" & fetchResult.Outcome.ToString())
                        Return False
                    End If

                    Dim activeManifest As ExchangeFileManifest = If(fetchResult.Manifest, manifest)
                    Dim activeSize As Long = fetchResult.ExpectedSize
                    Dim activeKey As Byte() = If(fetchResult.ReplacedContentKey, contentKey)
                    Dim fetchedPath As String = fetchResult.StagedPath
                    Dim clearStaging As Boolean = False
                    Dim workDir As String = Path.Combine(FileTempFolder(), Guid.NewGuid().ToString("N"))
                    Dim tempFiles As List(Of String) = Nothing
                    Try
                        Dim openOutcome As ExchangeFileOpenOutcome
                        Using src As New FileStream(fetchedPath, FileMode.Open, FileAccess.Read, FileShare.Read, ExchangeFileSender.CopyBufferBytes, FileOptions.SequentialScan)
                            openOutcome = ExchangeFileTransfer.OpenSegmentsToTempFiles(src, activeSize, activeManifest, activeKey, workDir, tempFiles)
                        End Using
                        If openOutcome <> ExchangeFileOpenOutcome.Opened Then
                            ' DEVICE-EXCHANGE 1.36 item HX / 1.45 item JD: discard staged bytes and checkpoint, place nothing, never send file-ack.
                            clearStaging = True
                            NoteFileFailure(rec.TransferId, "sealed-failed-" & openOutcome.ToString())
                            Return False
                        End If

                        Dim destFolder As String = FileInboxFolderProvider.Invoke()
                        Dim placed As IReadOnlyList(Of String) = FileInboxReceiver.PlaceVerifiedFiles(destFolder, activeManifest, tempFiles)
                        clearStaging = True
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
                        If fetchResult.ReplacedContentKey IsNot Nothing Then
                            Array.Clear(fetchResult.ReplacedContentKey, 0, fetchResult.ReplacedContentKey.Length)
                        End If
                        ExchangeFileTransfer.DeleteTempFiles(tempFiles)
                        DeleteTempDirectory(workDir)
                        If clearStaging Then ClearResumeCheckpoint(rec.TransferId)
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

    Private NotInheritable Class FileFetchResult
        Public ReadOnly Outcome As FileFetchOutcome
        Public ReadOnly StagedPath As String
        Public ReadOnly ServedOffset As Long
        Public ReadOnly ExpectedSize As Long
        Public ReadOnly Manifest As ExchangeFileManifest
        Public ReadOnly ReplacedContentKey As Byte()

        Public Sub New(outcome As FileFetchOutcome, Optional stagedPath As String = Nothing, Optional servedOffset As Long = 0L,
                       Optional expectedSize As Long = 0L, Optional manifest As ExchangeFileManifest = Nothing,
                       Optional replacedContentKey As Byte() = Nothing)
            Me.Outcome = outcome
            Me.StagedPath = stagedPath
            Me.ServedOffset = servedOffset
            Me.ExpectedSize = expectedSize
            Me.Manifest = manifest
            Me.ReplacedContentKey = replacedContentKey
        End Sub
    End Class

    Private Async Function FetchFileBytesAsync(session As ExchangeControlSession, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                               transferId As String, sourceDeviceId As String, expectedSize As Long,
                                               expectedManifest As ExchangeFileManifest, expectedContentKey As Byte(),
                                               ct As CancellationToken) As Task(Of FileFetchResult)
        Dim options As ExchangeControlOptions = session.ConnectionOptions
        Dim tag As String = ExchangeIds.ForLog(transferId)
        Dim paths As Tuple(Of String, String) = ResumePathsFor(transferId)
        Dim stagedPath As String = paths.Item1
        Dim ckptPath As String = paths.Item2

        Dim activeSize As Long = expectedSize
        Dim activeManifest As ExchangeFileManifest = expectedManifest
        Dim activeKey As Byte() = expectedContentKey
        Dim replacedKey As Byte() = Nothing
        Dim activeManifestSha As String = ManifestDigestHex(expectedManifest)
        Dim activeCkSha As String = ExchangeFileTransfer.Sha256Hex(expectedContentKey)

        Dim ckpt As FileResumeCheckpoint = Nothing
        If FileResumeCheckpoint.TryLoad(ckptPath, stagedPath, ckpt) Then
            If Not ckpt.Matches(activeSize, sourceDeviceId, activeManifestSha, activeCkSha) Then
                ClearResumeCheckpoint(transferId)
                ckpt = Nothing
            End If
        ElseIf File.Exists(ckptPath) OrElse File.Exists(stagedPath) Then
            ClearResumeCheckpoint(transferId)
        End If

        Dim resumeOffered As Boolean = ExchangeFileSender.FileResumeOffered(session)
        Dim failedClear As Boolean = False
        Try
            For attempt As Integer = 0 To 1
                Dim requestedOffset As Long = 0L
                Dim dataStream As ExchangeOpenResult = Await ExchangeSessions.HelloAsync(options.Transport, options.Server, options.Pin, options.Credentials,
                                                                                         options.ProductVersion, 0, ct).ConfigureAwait(False)
                Try
                    If Not dataStream.IsConnected Then Return New FileFetchResult(FileFetchOutcome.Failed)
                    If attempt = 0 AndAlso resumeOffered AndAlso ckpt IsNot Nothing AndAlso
                       ExchangeFileSender.FileResumeOffered(dataStream.Welcome.TextList("features")) Then
                        requestedOffset = ckpt.Offset
                    End If
                    Dim getFrame As ExchangeEnvelope = If(requestedOffset > 0L, ExchangeMessages.FileGet(transferId, requestedOffset), ExchangeMessages.FileGet(transferId))
                    Await dataStream.Writer.WriteAsync(getFrame, ct).ConfigureAwait(False)
                    Dim reply As ExchangeEnvelope = Await ExchangeFileSender.ReadFileReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)

                    If reply.Is(ExchangeEnvelopeTypes.Refused) Then
                        Dim reason As String = reply.Text("reason")
                        If String.Equals(reason, "not-found", StringComparison.Ordinal) Then
                            ClearResumeCheckpoint(transferId)
                            Return New FileFetchResult(FileFetchOutcome.NotFound)
                        End If
                        If CanRetryFileGet(requestedOffset, reply.Refusal()) Then
                            ' DEVICE-EXCHANGE 1.45 item JD: clear checkpoint and retry once from offset 0.
                            ClearResumeCheckpoint(transferId)
                            ckpt = Nothing
                            _ports.Log.Invoke("Exchange agent: file " & tag & " resume offset refused (invalid-payload), retrying from 0")
                            Continue For
                        End If
                        Return New FileFetchResult(FileFetchOutcome.Failed)
                    End If

                    If Not reply.Is(ExchangeEnvelopeTypes.FileData) OrElse
                       Not String.Equals(reply.Text("transferId"), transferId, StringComparison.Ordinal) Then
                        Return New FileFetchResult(FileFetchOutcome.Failed)
                    End If

                    Dim dataSize As Long = reply.Number("size")
                    Dim servedOffset As Long = If(reply.Has("offset"), reply.Number("offset"), 0L)
                    If Not ValidServedOffset(requestedOffset, servedOffset, dataSize) Then
                        ClearResumeCheckpoint(transferId)
                        Return New FileFetchResult(FileFetchOutcome.Failed)
                    End If

                    ' DEVICE-EXCHANGE 1.45 item JD: verify box, manifest, and CK on every fetch.
                    Dim dataManifest As ExchangeFileManifest = Nothing
                    Dim dataCk As Byte() = Nothing
                    Dim dataBoxOutcome As ExchangeFileBoxOpenOutcome = ExchangeFileTransfer.OpenBox(
                        transferId, sourceDeviceId, reply.Record("box"), ownDeviceId, ownKey,
                        Function(devId) session.Sealed.ManualTrustedKeyOf(devId), dataManifest, dataCk)
                    If dataBoxOutcome <> ExchangeFileBoxOpenOutcome.Opened OrElse dataManifest Is Nothing OrElse
                       dataSize <> ExchangeFileTransfer.SealedSizeFor(dataManifest.TotalClearBytes()) Then
                        If dataCk IsNot Nothing Then Array.Clear(dataCk, 0, dataCk.Length)
                        ClearResumeCheckpoint(transferId)
                        Return New FileFetchResult(FileFetchOutcome.Failed)
                    End If

                    Dim dataManifestSha As String = ManifestDigestHex(dataManifest)
                    Dim dataCkSha As String = ExchangeFileTransfer.Sha256Hex(dataCk)
                    Dim matchesExpected As Boolean = (dataSize = activeSize) AndAlso
                                                     FixedEqualsText(dataManifestSha, activeManifestSha) AndAlso
                                                     FixedEqualsText(dataCkSha, activeCkSha)
                    If Not matchesExpected Then
                        ClearResumeCheckpoint(transferId)
                        ckpt = Nothing
                        If servedOffset > 0L Then
                            If attempt = 0 Then
                                If replacedKey IsNot Nothing Then Array.Clear(replacedKey, 0, replacedKey.Length)
                                replacedKey = dataCk
                                activeKey = dataCk
                                activeManifest = dataManifest
                                activeSize = dataSize
                                activeManifestSha = dataManifestSha
                                activeCkSha = dataCkSha
                                _ports.Log.Invoke("Exchange agent: file " & tag & " manifest or content key changed on resume, retrying from 0")
                                Continue For
                            End If
                            Array.Clear(dataCk, 0, dataCk.Length)
                            Return New FileFetchResult(FileFetchOutcome.Failed)
                        Else
                            If replacedKey IsNot Nothing Then Array.Clear(replacedKey, 0, replacedKey.Length)
                            replacedKey = dataCk
                            activeKey = dataCk
                            activeManifest = dataManifest
                            activeSize = dataSize
                            activeManifestSha = dataManifestSha
                            activeCkSha = dataCkSha
                        End If
                    Else
                        Array.Clear(dataCk, 0, dataCk.Length)
                    End If

                    Dim copyOutcome As Tuple(Of Boolean, Long) = Await CopyFileIntoStagedAsync(dataStream.Stream, stagedPath, servedOffset, activeSize, ct).ConfigureAwait(False)
                    If copyOutcome.Item1 AndAlso (servedOffset + copyOutcome.Item2) = activeSize Then
                        Dim handoffKey As Byte() = replacedKey
                        replacedKey = Nothing
                        Return New FileFetchResult(FileFetchOutcome.Fetched, stagedPath, servedOffset, activeSize, activeManifest, handoffKey)
                    End If

                    ' Partial network drop: retain the largest sealed-segment border strictly below activeSize.
                    Dim totalWritten As Long = servedOffset + copyOutcome.Item2
                    If totalWritten >= activeSize Then
                        ClearResumeCheckpoint(transferId)
                        Return New FileFetchResult(FileFetchOutcome.Failed)
                    End If
                    Dim aligned As Long = ExchangeFileTransfer.AlignResumeOffset(totalWritten, activeSize)
                    If aligned > 0L AndAlso File.Exists(stagedPath) Then
                        TruncateFileTo(stagedPath, aligned)
                        Dim nextCkpt As New FileResumeCheckpoint(activeSize, aligned, sourceDeviceId, activeManifestSha, activeCkSha)
                        Try
                            nextCkpt.Save(ckptPath)
                        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                            _ports.Log.Invoke("Exchange agent: file " & tag & " interrupted, the resume offset was not saved: " & ex.GetType().Name)
                            Return New FileFetchResult(FileFetchOutcome.Failed)
                        End Try
                        _ports.Log.Invoke("Exchange agent: file " & tag & " interrupted, saved resume offset " & aligned.ToString(CultureInfo.InvariantCulture))
                    Else
                        ClearResumeCheckpoint(transferId)
                    End If
                    Return New FileFetchResult(FileFetchOutcome.Failed)
                Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException
                    Return New FileFetchResult(FileFetchOutcome.Failed)
                Finally
                    dataStream.Dispose()
                End Try
            Next
            failedClear = True
            Return New FileFetchResult(FileFetchOutcome.Failed)
        Finally
            If replacedKey IsNot Nothing Then Array.Clear(replacedKey, 0, replacedKey.Length)
            If failedClear Then ClearResumeCheckpoint(transferId)
        End Try
    End Function

    Friend Shared Function CanRetryFileGet(requestedOffset As Long, refusal As ExchangeRefusal) As Boolean
        ' Only the first request can carry an offset.
        Return requestedOffset > 0L AndAlso refusal = ExchangeRefusal.InvalidPayload
    End Function

    Friend Shared Function ValidServedOffset(requestedOffset As Long, servedOffset As Long, size As Long) As Boolean
        If size <= 0L Then Return False
        If servedOffset = 0L Then Return True
        Return servedOffset = requestedOffset AndAlso ExchangeFileTransfer.IsValidResumeOffset(servedOffset, size)
    End Function

    Friend Shared Async Function CopyFileIntoStagedAsync(source As Stream, path As String, startOffset As Long, totalSize As Long,
                                                          ct As CancellationToken) As Task(Of Tuple(Of Boolean, Long))
        Dim remaining As Long = totalSize - startOffset
        If remaining <= 0L Then Return Tuple.Create(False, 0L)
        Dim folder As String = System.IO.Path.GetDirectoryName(path)
        If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
        Dim buffer(ExchangeFileSender.CopyBufferBytes - 1) As Byte
        Dim written As Long = 0L
        Try
            Dim mode As FileMode = If(startOffset > 0L, FileMode.Open, FileMode.Create)
            Dim access As FileAccess = If(startOffset > 0L, FileAccess.ReadWrite, FileAccess.Write)
            Using target As New FileStream(path, mode, access, FileShare.None, ExchangeFileSender.CopyBufferBytes, True)
                If startOffset > 0L Then
                    If target.Length < startOffset Then Return Tuple.Create(False, 0L)
                    target.SetLength(startOffset)
                    target.Position = startOffset
                End If
                Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                    While remaining > 0L
                        linked.CancelAfter(ExchangeFileSender.IdleMs)
                        Dim got As Integer = Await source.ReadAsync(buffer, 0, CInt(Math.Min(remaining, CLng(buffer.Length))), linked.Token).ConfigureAwait(False)
                        If got <= 0 Then
                            Await target.FlushAsync(CancellationToken.None).ConfigureAwait(False)
                            Return Tuple.Create(False, written)
                        End If
                        Await target.WriteAsync(buffer, 0, got, ct).ConfigureAwait(False)
                        written += CLng(got)
                        remaining -= CLng(got)
                    End While
                    ' The server closes the data stream after the exact sealed suffix (item JD).
                    linked.CancelAfter(ExchangeFileSender.IdleMs)
                    If Await source.ReadAsync(buffer, 0, 1, linked.Token).ConfigureAwait(False) <> 0 Then
                        Return Tuple.Create(False, written)
                    End If
                End Using
                Await target.FlushAsync(ct).ConfigureAwait(False)
            End Using
            Return Tuple.Create(True, written)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ObjectDisposedException
            Return Tuple.Create(False, written)
        End Try
    End Function

    Private Shared Sub TruncateFileTo(path As String, length As Long)
        Try
            If Not String.IsNullOrEmpty(path) AndAlso File.Exists(path) Then
                Using fs As New FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None)
                    If fs.Length > length Then fs.SetLength(length)
                End Using
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ' ---------------------------------------------------------------------------------------------- sender operations (CLI)

    ''' <summary>Sends files to another device of the account (<see cref="ExchangeFileSender"/>); a pushed stage ends the wait early.</summary>
    Public Async Function SendFilesAsync(targetDeviceId As String, filePaths As IReadOnlyList(Of String),
                                         waitForDelivery As Boolean, timeoutSeconds As Integer, ct As CancellationToken) As Task(Of ExchangeFileSendResult)
        Dim session As ExchangeControlSession = CurrentOnlineSession()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Offline)
        End If

        Dim transferId As String = ExchangeIds.NewId()
        Dim waiterTcs As New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously)
        If waitForDelivery Then
            SyncLock _fileLock
                _fileWaiters(transferId) = waiterTcs
            End SyncLock
        End If
        Try
            Return Await ExchangeFileSender.SendAsync(session, KeyStore(), _ports.Log, transferId, waiterTcs, targetDeviceId, filePaths,
                                                      waitForDelivery, timeoutSeconds, ct).ConfigureAwait(False)
        Finally
            If waitForDelivery Then
                SyncLock _fileLock
                    _fileWaiters.Remove(transferId)
                End SyncLock
            End If
        End Try
    End Function

    Public Async Function ListOutgoingFilesAsync(includeCompleted As Boolean, ct As CancellationToken) As Task(Of ExchangeFileQueueResult)
        Dim session As ExchangeControlSession = CurrentOnlineSession()
        If session Is Nothing OrElse Not session.Model.HasSnapshot Then
            Return New ExchangeFileQueueResult(False, failureCode:="offline")
        End If
        If Not ExchangeFileSender.FeaturesOffered(session) Then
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
        If Not ExchangeFileSender.FeaturesOffered(session) Then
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
        Dim folder As String = If(FileTempFolderProvider IsNot Nothing, FileTempFolderProvider.Invoke(), Path.Combine(Path.GetTempPath(), "FastMediaSorter-files"))
        Directory.CreateDirectory(folder)
        If Interlocked.Exchange(_fileTempSwept, 1) = 0 Then SweepFileTemp(folder)
        Return folder
    End Function

    Friend Function FileResumeFolder() As String
        Dim folder As String = Path.Combine(FileTempFolder(), "resume")
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Friend Function ResumePathsFor(transferId As String) As Tuple(Of String, String)
        Dim idHash As String = ExchangeFileTransfer.Sha256Hex(Encoding.UTF8.GetBytes(If(transferId, "")))
        Dim folder As String = FileResumeFolder()
        Return Tuple.Create(Path.Combine(folder, idHash & ".fmsfile"), Path.Combine(folder, idHash & ".fmsckpt"))
    End Function

    Friend Sub ClearResumeCheckpoint(transferId As String)
        Dim paths As Tuple(Of String, String) = ResumePathsFor(transferId)
        DeleteFileTemp(paths.Item1)
        DeleteFileTemp(paths.Item2)
        DeleteFileTemp(paths.Item2 & ".tmp")
    End Sub

    Private Sub ClearAllResumeCheckpoints()
        Try
            Dim root As String = If(FileTempFolderProvider IsNot Nothing, FileTempFolderProvider.Invoke(), Path.Combine(Path.GetTempPath(), "FastMediaSorter-files"))
            Dim resumeDir As String = Path.Combine(root, "resume")
            If Directory.Exists(resumeDir) Then
                For Each f As String In Directory.EnumerateFiles(resumeDir)
                    DeleteFileTemp(f)
                Next
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    Private Shared Sub SweepFileTemp(folder As String)
        Try
            Dim limit As DateTime = DateTime.UtcNow.AddDays(-1)
            For Each stale As String In Directory.EnumerateFiles(folder, "*.fmsfile")
                If File.GetLastWriteTimeUtc(stale) < limit Then DeleteFileTemp(stale)
            Next
            Dim resumeDir As String = Path.Combine(folder, "resume")
            If Directory.Exists(resumeDir) Then
                Dim resumeLimit As DateTime = DateTime.UtcNow.AddDays(-7)
                For Each stale As String In Directory.EnumerateFiles(resumeDir)
                    If File.GetLastWriteTimeUtc(stale) < resumeLimit Then DeleteFileTemp(stale)
                Next
            End If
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
