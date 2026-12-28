Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0938: the receive side of targeted sealed file delivery (DEVICE-EXCHANGE items HT-HZ) for a host that is not
' the Share Manager. The flow is the Share Manager agent's (ExchangeDeviceAgent.Files.vb): list the inbox, open the box,
' fetch the sealed bytes on a data stream, open them into temp files, place them under safe free names, acknowledge.
' Nothing here reads a product setting or a product folder: the host names the destination folder on every call.
' Logs carry only 8-hex tags and counts, never a file name or a raw id.

''' <summary>How one receive pass ended.</summary>
Public Enum ExchangeKitReceiveOutcome
    ''' <summary>The pass ran; <see cref="ExchangeKitReceiveResult.Files"/> lists what was taken (it may be empty).</summary>
    Done = 0
    ''' <summary>No live connection or no directory within the wait.</summary>
    Offline = 1
    ''' <summary>The device token is missing or no longer accepted: sign in again.</summary>
    SignInAgain = 2
    ''' <summary>The server does not deliver files (no `files` or `sealed` feature).</summary>
    UnsupportedByServer = 3
    ''' <summary>This device has no usable key: sign in again to present one.</summary>
    MissingOwnKey = 4
End Enum

''' <summary>One transfer taken into the host's folder.</summary>
Public NotInheritable Class ExchangeKitReceivedFiles
    Public ReadOnly Property TransferId As String
    Public ReadOnly Property SourceDeviceId As String
    ''' <summary>"" when the sender is not in the directory.</summary>
    Public ReadOnly Property SourceDeviceName As String
    Public ReadOnly Property FilePaths As IReadOnlyList(Of String)
    ''' <summary>False when the server did not confirm the acknowledgement; the files are on disk either way.</summary>
    Public ReadOnly Property Acknowledged As Boolean

    Friend Sub New(transferId As String, sourceDeviceId As String, sourceDeviceName As String,
                   filePaths As IReadOnlyList(Of String), acknowledged As Boolean)
        Me.TransferId = If(transferId, "")
        Me.SourceDeviceId = If(sourceDeviceId, "")
        Me.SourceDeviceName = If(sourceDeviceName, "")
        Me.FilePaths = If(filePaths, Array.Empty(Of String)())
        Me.Acknowledged = acknowledged
    End Sub
End Class

''' <summary>The result of one <see cref="ExchangeKitClient.ReceiveFilesAsync"/>.</summary>
Public NotInheritable Class ExchangeKitReceiveResult
    Public ReadOnly Property Outcome As ExchangeKitReceiveOutcome
    Public ReadOnly Property Files As IReadOnlyList(Of ExchangeKitReceivedFiles)
    ''' <summary>Transfers left in the inbox this pass (not for this device, untrusted sender, failed check, backed off).</summary>
    Public ReadOnly Property Skipped As Integer

    Friend Sub New(outcome As ExchangeKitReceiveOutcome, Optional files As IReadOnlyList(Of ExchangeKitReceivedFiles) = Nothing,
                   Optional skipped As Integer = 0)
        Me.Outcome = outcome
        Me.Files = If(files, Array.Empty(Of ExchangeKitReceivedFiles)())
        Me.Skipped = skipped
    End Sub
End Class

''' <summary>The server announced new files for this device; call <see cref="ExchangeKitClient.ReceiveFilesAsync"/>.</summary>
Public NotInheritable Class ExchangeKitFilesArrivingEventArgs
    Inherits EventArgs
    Public ReadOnly Property EntryId As String
    Friend Sub New(entryId As String)
        Me.EntryId = If(entryId, "")
    End Sub
End Class

Partial Public NotInheritable Class ExchangeKitClient

    Private Const FileRequestTimeoutMs As Integer = 15000
    Private Const FileMaxPasses As Integer = 8
    Private ReadOnly _receiveGate As New SemaphoreSlim(1, 1)
    Private ReadOnly _receiveFailures As New Dictionary(Of String, Long)(StringComparer.Ordinal)

    ''' <summary>Raised (off the UI thread) when the server says files arrived for an entry while one of its sessions is
    ''' open. It is a wake signal only: a host also runs a pass after sign-in and on its own interval.</summary>
    Public Event FilesArriving As EventHandler(Of ExchangeKitFilesArrivingEventArgs)

    Friend Sub RaiseFilesArriving(entryId As String)
        Try
            RaiseEvent FilesArriving(Me, New ExchangeKitFilesArrivingEventArgs(entryId))
        Catch ex As Exception When Not TypeOf ex Is OutOfMemoryException
            _ports.Log.Invoke("Exchange kit: a files-arriving handler failed (" & ex.GetType().Name & ")")
        End Try
    End Sub

    ''' <summary>Takes every file the server holds for this device into <paramref name="destinationFolder"/> (created when
    ''' missing) under safe names, never over an existing file, and acknowledges each transfer. A transfer that fails its
    ''' check is left unacknowledged and backed off. One pass at a time per client.</summary>
    ''' <param name="timeoutMs">The longest the wait for the account's directory takes.</param>
    Public Async Function ReceiveFilesAsync(entryId As String, destinationFolder As String, timeoutMs As Integer,
                                            Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitReceiveResult)
        If String.IsNullOrWhiteSpace(destinationFolder) Then Throw New ArgumentException("a folder is required", NameOf(destinationFolder))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Try
            Dim address As ExchangeServerAddress = Nothing
            CredentialsOf(entry, address)
        Catch ex As ExchangeKitSignInRequiredException
            Return New ExchangeKitReceiveResult(ExchangeKitReceiveOutcome.SignInAgain)
        End Try
        Await _receiveGate.WaitAsync(ct).ConfigureAwait(False)
        Try
            Return Await WithSessionAsync(Of ExchangeKitReceiveResult)(entry, ct, Async Function(session)
                Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
                Dim control As ExchangeControlSession = session.LiveControlSession()
                Dim online As Boolean = control IsNot Nothing AndAlso control.State = ExchangeAgentState.Online AndAlso control.Model.HasSnapshot
                Dim offered As Boolean = online AndAlso ExchangeFileSender.FeaturesOffered(control) AndAlso control.Sealed.ServerSealed
                Using ownKey As ExchangeDeviceKey = If(online, _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId), Nothing)
                    Dim decided As ExchangeKitReceiveOutcome? = ExchangeKitFileReceive.Gate(
                        control IsNot Nothing AndAlso control.State = ExchangeAgentState.SignInAgain, online, offered, ownKey IsNot Nothing)
                    If decided.HasValue Then Return New ExchangeKitReceiveResult(decided.Value)
                    Return Await ReceivePassAsync(control, entry.DeviceId, ownKey, destinationFolder, ct).ConfigureAwait(False)
                End Using
            End Function).ConfigureAwait(False)
        Catch ex As ExchangeKitSignInRequiredException
            Return New ExchangeKitReceiveResult(ExchangeKitReceiveOutcome.SignInAgain)
        Finally
            _receiveGate.Release()
        End Try
    End Function

    Private Async Function ReceivePassAsync(session As ExchangeControlSession, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                            folder As String, ct As CancellationToken) As Task(Of ExchangeKitReceiveResult)
        Dim taken As New List(Of ExchangeKitReceivedFiles)()
        Dim skippedTotal As Integer = 0
        Dim since As Long = 0L
        For pass As Integer = 1 To FileMaxPasses
            ct.ThrowIfCancellationRequested()
            Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileList(since),
                                                                       New String() {ExchangeEnvelopeTypes.FileQueue},
                                                                       FileRequestTimeoutMs, ct).ConfigureAwait(False)
            If reply Is Nothing OrElse Not reply.Is(ExchangeEnvelopeTypes.FileQueue) Then Exit For
            Dim records As IReadOnlyList(Of String) = reply.Records("records")
            If records Is Nothing OrElse records.Count = 0 Then Exit For
            Dim progressed As Boolean = False
            Dim skipped As Long = 0L
            For Each raw As String In records
                Dim rec As ExchangeKitFileReceive.QueueRecord = Nothing
                Dim got As ExchangeKitReceivedFiles = Nothing
                If ExchangeKitFileReceive.QueueRecord.TryParse(raw, rec) Then
                    got = Await TakeTransferAsync(session, ownDeviceId, ownKey, rec, folder, ct).ConfigureAwait(False)
                End If
                If got Is Nothing Then
                    skipped += 1L
                    Continue For
                End If
                If got.FilePaths.Count > 0 Then taken.Add(got)
                If got.Acknowledged Then progressed = True Else skipped += 1L
            Next
            skippedTotal += CInt(Math.Min(Integer.MaxValue, skipped))
            If Not reply.Flag("more") OrElse Not progressed Then Exit For
            since += skipped
        Next
        Return New ExchangeKitReceiveResult(ExchangeKitReceiveOutcome.Done, taken, skippedTotal)
    End Function

    ''' <summary>Nothing when the transfer stays in the inbox; a result with no paths when the server no longer holds it.</summary>
    Private Async Function TakeTransferAsync(session As ExchangeControlSession, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                             rec As ExchangeKitFileReceive.QueueRecord, folder As String,
                                             ct As CancellationToken) As Task(Of ExchangeKitReceivedFiles)
        Dim manifest As ExchangeFileManifest = Nothing
        Dim contentKey As Byte() = Nothing
        Try
            Dim opened As ExchangeFileBoxOpenOutcome = ExchangeFileTransfer.OpenBox(
                rec.TransferId, rec.SourceDeviceId, rec.BoxJson, ownDeviceId, ownKey,
                Function(devId) session.Sealed.ManualTrustedKeyOf(devId), manifest, contentKey)
            If opened <> ExchangeFileBoxOpenOutcome.Opened Then
                If opened = ExchangeFileBoxOpenOutcome.Malformed OrElse opened = ExchangeFileBoxOpenOutcome.TagFailed Then
                    NoteReceiveFailure(rec.TransferId, "box-" & opened.ToString())
                End If
                Return Nothing
            End If
            If manifest Is Nothing OrElse rec.Size <> ExchangeFileTransfer.SealedSizeFor(manifest.TotalClearBytes()) Then
                NoteReceiveFailure(rec.TransferId, "size-mismatch")
                Return Nothing
            End If
            If IsReceiveBackedOff(rec.TransferId) Then Return Nothing

            Dim temp As String = ExchangeKitFileReceive.TempFolder()
            Dim fetched As String = Nothing
            Dim workDir As String = Path.Combine(temp, Guid.NewGuid().ToString("N"))
            Dim tempFiles As List(Of String) = Nothing
            Try
                Dim fetch As Integer = Await FetchSealedAsync(session, rec.TransferId, rec.Size, temp, ct).ConfigureAwait(False)
                fetched = _lastFetched
                If fetch = 1 Then
                    ' the server no longer holds it (another pass took it): acknowledge nothing, count it as handled
                    Return New ExchangeKitReceivedFiles(rec.TransferId, rec.SourceDeviceId, "", Nothing, acknowledged:=True)
                End If
                If fetch <> 0 Then
                    NoteReceiveFailure(rec.TransferId, "fetch")
                    Return Nothing
                End If
                Dim openOutcome As ExchangeFileOpenOutcome
                Using src As New FileStream(fetched, FileMode.Open, FileAccess.Read, FileShare.Read, ExchangeFileSender.CopyBufferBytes, FileOptions.SequentialScan)
                    openOutcome = ExchangeFileTransfer.OpenSegmentsToTempFiles(src, rec.Size, manifest, contentKey, workDir, tempFiles)
                End Using
                If openOutcome <> ExchangeFileOpenOutcome.Opened Then
                    ' item HX: on a failed check place nothing and send no file-ack
                    NoteReceiveFailure(rec.TransferId, "sealed-failed-" & openOutcome.ToString())
                    Return Nothing
                End If
                Dim names As New List(Of String)(manifest.Files.Count)
                For Each f In manifest.Files
                    names.Add(f.Name)
                Next
                Dim placed As IReadOnlyList(Of String) = ExchangeKitFileReceive.Place(folder, names, tempFiles)
                ClearReceiveFailure(rec.TransferId)
                Dim acked As Boolean = Await AckAsync(session, rec.TransferId, ct).ConfigureAwait(False)
                _ports.Log.Invoke("Exchange kit: file " & ExchangeIds.ForLog(rec.TransferId) & " received (" & placed.Count.ToString(Globalization.CultureInfo.InvariantCulture) & " file(s))")
                Return New ExchangeKitReceivedFiles(rec.TransferId, rec.SourceDeviceId, DeviceNameOf(session, rec.SourceDeviceId), placed, acked)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                NoteReceiveFailure(rec.TransferId, "deposit-" & ex.GetType().Name)
                Return Nothing
            Finally
                ExchangeFileTransfer.DeleteTempFiles(tempFiles)
                ExchangeKitFileReceive.DeleteQuietly(fetched, workDir)
            End Try
        Finally
            If contentKey IsNot Nothing Then Array.Clear(contentKey, 0, contentKey.Length)
        End Try
    End Function

    ' one pass at a time (_receiveGate), so the staged path can ride beside the integer outcome
    Private _lastFetched As String

    ''' <returns>0 fetched (path in <see cref="_lastFetched"/>), 1 not found, 2 failed.</returns>
    Private Async Function FetchSealedAsync(session As ExchangeControlSession, transferId As String, expectedSize As Long,
                                            temp As String, ct As CancellationToken) As Task(Of Integer)
        _lastFetched = Nothing
        Dim options As ExchangeControlOptions = session.ConnectionOptions
        Dim dataStream As ExchangeOpenResult = Await ExchangeSessions.HelloAsync(options.Transport, options.Server, options.Pin, options.Credentials,
                                                                                 options.ProductVersion, 0, ct).ConfigureAwait(False)
        Dim tempPath As String = Nothing
        Try
            If Not dataStream.IsConnected Then Return 2
            Await dataStream.Writer.WriteAsync(ExchangeMessages.FileGet(transferId), ct).ConfigureAwait(False)
            Dim reply As ExchangeEnvelope = Await ExchangeFileSender.ReadFileReplyAsync(dataStream.Reader, ct).ConfigureAwait(False)
            If reply.Is(ExchangeEnvelopeTypes.Refused) Then
                Return If(String.Equals(reply.Text("reason"), "not-found", StringComparison.Ordinal), 1, 2)
            End If
            If Not reply.Is(ExchangeEnvelopeTypes.FileData) OrElse
               Not String.Equals(reply.Text("transferId"), transferId, StringComparison.Ordinal) OrElse
               reply.Number("size") <> expectedSize Then Return 2
            tempPath = Path.Combine(temp, Guid.NewGuid().ToString("N") & ".fmsfile")
            Dim buffer(ExchangeFileSender.CopyBufferBytes - 1) As Byte
            Dim remaining As Long = expectedSize
            Using target As New FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, ExchangeFileSender.CopyBufferBytes, True)
                Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                    While remaining > 0L
                        linked.CancelAfter(ExchangeFileSender.IdleMs)
                        Dim got As Integer = Await dataStream.Stream.ReadAsync(buffer, 0, CInt(Math.Min(remaining, CLng(buffer.Length))), linked.Token).ConfigureAwait(False)
                        If got <= 0 Then Return 2
                        Await target.WriteAsync(buffer, 0, got, ct).ConfigureAwait(False)
                        remaining -= CLng(got)
                    End While
                End Using
                Await target.FlushAsync(ct).ConfigureAwait(False)
            End Using
            _lastFetched = tempPath
            tempPath = Nothing
            Return 0
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ExchangeWireException OrElse TypeOf ex Is ObjectDisposedException OrElse
                                   (TypeOf ex Is OperationCanceledException AndAlso Not ct.IsCancellationRequested)
            Return 2
        Finally
            dataStream.Dispose()
            If tempPath IsNot Nothing Then ExchangeKitFileReceive.DeleteQuietly(tempPath, Nothing)
        End Try
    End Function

    Private Async Function AckAsync(session As ExchangeControlSession, transferId As String, ct As CancellationToken) As Task(Of Boolean)
        Dim reply As ExchangeEnvelope = Await session.RequestAsync(ExchangeMessages.FileAck(transferId),
                                                                   New String() {ExchangeEnvelopeTypes.FileOk},
                                                                   FileRequestTimeoutMs, ct).ConfigureAwait(False)
        If reply Is Nothing Then Return False
        If reply.Is(ExchangeEnvelopeTypes.FileOk) Then Return True
        Return String.Equals(reply.Text("reason"), "not-found", StringComparison.Ordinal)
    End Function

    Private Shared Function DeviceNameOf(session As ExchangeControlSession, deviceId As String) As String
        If Not session.Model.HasSnapshot Then Return ""
        For Each d As ExchangeDeviceRecord In session.Model.Snapshot().Devices
            If String.Equals(d.DeviceId, deviceId, StringComparison.Ordinal) Then Return If(d.DeviceName, "")
        Next
        Return ""
    End Function

    Private Function IsReceiveBackedOff(transferId As String) As Boolean
        SyncLock _receiveFailures
            Dim retryAt As Long
            Return _receiveFailures.TryGetValue(transferId, retryAt) AndAlso Environment.TickCount64 < retryAt
        End SyncLock
    End Function

    Private Sub NoteReceiveFailure(transferId As String, what As String)
        SyncLock _receiveFailures
            _receiveFailures(transferId) = Environment.TickCount64 + 5L * 60000L
        End SyncLock
        _ports.Log.Invoke("Exchange kit: file " & ExchangeIds.ForLog(transferId) & " " & what)
    End Sub

    Private Sub ClearReceiveFailure(transferId As String)
        SyncLock _receiveFailures
            _receiveFailures.Remove(transferId)
        End SyncLock
    End Sub

End Class

''' <summary>The pure parts of the kit's file receive: the gate, safe names, placing, the inbox record.</summary>
Friend NotInheritable Class ExchangeKitFileReceive

    Private Sub New()
    End Sub

    ''' <summary>The outcome that stops a pass before it starts, or Nothing when the pass may run.</summary>
    Friend Shared Function Gate(signInAgain As Boolean, online As Boolean, filesOffered As Boolean, hasOwnKey As Boolean) As ExchangeKitReceiveOutcome?
        If signInAgain Then Return ExchangeKitReceiveOutcome.SignInAgain
        If Not online Then Return ExchangeKitReceiveOutcome.Offline
        If Not filesOffered Then Return ExchangeKitReceiveOutcome.UnsupportedByServer
        If Not hasOwnKey Then Return ExchangeKitReceiveOutcome.MissingOwnKey
        Return Nothing
    End Function

    Private Shared ReadOnly Reserved As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}
    Private Shared ReadOnly Invalid As New HashSet(Of Char)(Path.GetInvalidFileNameChars())

    ''' <summary>A manifest name as a safe Windows file name (the Share Manager's FileInboxReceiver rule).</summary>
    Friend Shared Function SafeName(name As String) As String
        Dim raw As String = If(name, "").Trim()
        If raw.Length = 0 Then Return "file"
        Dim sb As New StringBuilder(raw.Length)
        For Each ch As Char In raw
            Dim code As Integer = AscW(ch)
            sb.Append(If(code < &H20 OrElse code = &H7F OrElse ch = "/"c OrElse ch = "\"c OrElse Invalid.Contains(ch), "_"c, ch))
        Next
        Dim cleaned As String = sb.ToString().TrimEnd("."c, " "c)
        If cleaned.Length = 0 OrElse cleaned = "." OrElse cleaned = ".." Then Return "file"
        If Reserved.Contains(Path.GetFileNameWithoutExtension(cleaned)) Then cleaned = "_" & cleaned
        If cleaned.Length > 200 Then
            Dim ext As String = Path.GetExtension(cleaned)
            If ext.Length > 32 Then ext = ext.Substring(0, 32)
            Dim keep As Integer = Math.Max(1, 200 - ext.Length)
            Dim stem As String = Path.GetFileNameWithoutExtension(cleaned)
            If stem.Length > keep Then stem = stem.Substring(0, keep).TrimEnd("."c, " "c)
            If stem.Length = 0 Then stem = "file"
            cleaned = stem & ext
        End If
        Return cleaned
    End Function

    ''' <summary>Moves each temp file into <paramref name="folder"/> under its safe name, or "name (n)" when taken.</summary>
    Friend Shared Function Place(folder As String, names As IReadOnlyList(Of String), tempPaths As IReadOnlyList(Of String)) As IReadOnlyList(Of String)
        If names Is Nothing OrElse tempPaths Is Nothing OrElse names.Count <> tempPaths.Count Then
            Throw New ArgumentException("the temp files do not match the manifest")
        End If
        Directory.CreateDirectory(folder)
        Dim placed As New List(Of String)(names.Count)
        For i As Integer = 0 To names.Count - 1
            Dim name As String = SafeName(names(i))
            Dim done As String = Nothing
            For n As Integer = 1 To 9999
                Dim candidate As String = Path.Combine(folder, If(n = 1, name,
                    Path.GetFileNameWithoutExtension(name) & " (" & n.ToString(Globalization.CultureInfo.InvariantCulture) & ")" & Path.GetExtension(name)))
                If File.Exists(candidate) OrElse Directory.Exists(candidate) Then Continue For
                Try
                    File.Move(tempPaths(i), candidate)
                    done = candidate
                    Exit For
                Catch ex As IOException When File.Exists(candidate)
                    ' taken between the check and the move: try the next name
                End Try
            Next
            If done Is Nothing Then Throw New IOException("no free file name in the folder")
            placed.Add(done)
        Next
        Return placed
    End Function

    Private Shared _swept As Integer

    Friend Shared Function TempFolder() As String
        Dim folder As String = Path.Combine(Path.GetTempPath(), "Sza.ExchangeKit-files")
        Directory.CreateDirectory(folder)
        If Interlocked.Exchange(_swept, 1) = 0 Then
            Try
                Dim limit As DateTime = DateTime.UtcNow.AddDays(-1)
                For Each stale As String In Directory.EnumerateFiles(folder, "*.fmsfile")
                    If File.GetLastWriteTimeUtc(stale) < limit Then DeleteQuietly(stale, Nothing)
                Next
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        End If
        Return folder
    End Function

    Friend Shared Sub DeleteQuietly(filePath As String, folder As String)
        Try
            If Not String.IsNullOrEmpty(filePath) AndAlso File.Exists(filePath) Then File.Delete(filePath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
        Try
            If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ''' <summary>One record of the `file-queue` answer.</summary>
    Friend NotInheritable Class QueueRecord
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

        Public Shared Function TryParse(raw As String, ByRef record As QueueRecord) As Boolean
            record = Nothing
            If String.IsNullOrEmpty(raw) Then Return False
            Try
                Using doc As JsonDocument = JsonDocument.Parse(raw)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind <> JsonValueKind.Object Then Return False
                    Dim tid, src, sz, box As JsonElement
                    Dim size As Long
                    If Not root.TryGetProperty("transferId", tid) OrElse tid.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("sourceDeviceId", src) OrElse src.ValueKind <> JsonValueKind.String Then Return False
                    If Not root.TryGetProperty("size", sz) OrElse sz.ValueKind <> JsonValueKind.Number OrElse Not sz.TryGetInt64(size) OrElse size < 0L Then Return False
                    If Not root.TryGetProperty("box", box) OrElse box.ValueKind <> JsonValueKind.Object Then Return False
                    record = New QueueRecord(tid.GetString(), src.GetString(), size, box.GetRawText())
                    Return True
                End Using
            Catch ex As JsonException
                Return False
            End Try
        End Function
    End Class

End Class
