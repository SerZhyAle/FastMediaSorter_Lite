#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' The sending half of targeted sealed file delivery (DEVICE-EXCHANGE 1.36, items HT-HZ, FMSWIN-0801), used by the Share
' Manager's agent and by the package facade (FMSWIN-0917). No user-facing string; logs carry only `ExchangeIds.ForLog` tags.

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

Friend NotInheritable Class ExchangeFileSender

    Friend Const IdleMs As Integer = 60000
    Friend Const CopyBufferBytes As Integer = 81920
    Private Const RequestTimeoutMs As Integer = 15000
    Private Const StatePollIntervalMs As Integer = 5000

    Private Sub New()
    End Sub

    Friend Shared Function FeaturesOffered(session As ExchangeControlSession) As Boolean
        If session Is Nothing Then Return False
        Dim features As IReadOnlyList(Of String) = session.Features
        Return features IsNot Nothing AndAlso
               features.Contains(ExchangeSealedNames.FeatureSealed) AndAlso
               features.Contains(ExchangeWire.FeatureFiles)
    End Function

    ''' <summary>DEVICE-EXCHANGE 1.45 item JC: True when `features` (`welcome.features` or `enrolled.features`) lists
    ''' `sealed`, `files`, and `file-resume`.</summary>
    Friend Shared Function FileResumeOffered(features As IReadOnlyList(Of String)) As Boolean
        Return features IsNot Nothing AndAlso
               features.Contains(ExchangeSealedNames.FeatureSealed) AndAlso
               features.Contains(ExchangeWire.FeatureFiles) AndAlso
               features.Contains(ExchangeWire.FeatureFileResume)
    End Function

    ''' <summary>DEVICE-EXCHANGE 1.45 item JC: True when the connected session advertises `file-resume` alongside `files` and `sealed`.</summary>
    Friend Shared Function FileResumeOffered(session As ExchangeControlSession) As Boolean
        If session Is Nothing Then Return False
        Return FileResumeOffered(session.Features)
    End Function

    ''' <summary>Seals and uploads <paramref name="filePaths"/> to <paramref name="targetDeviceId"/> on a fresh data stream,
    ''' optionally waiting for delivery (`delivered`, `cancelled`, or timeout).</summary>
    ''' <param name="session">An online session that holds the directory.</param>
    ''' <param name="waiterTcs">Completed by a caller that hears the stage pushed; the stage is polled in any case.</param>
    Friend Shared Async Function SendAsync(session As ExchangeControlSession, keys As IExchangeDeviceKeyStore, log As Action(Of String),
                                           transferId As String, waiterTcs As TaskCompletionSource(Of String),
                                           targetDeviceId As String, filePaths As IReadOnlyList(Of String),
                                           waitForDelivery As Boolean, timeoutSeconds As Integer, ct As CancellationToken) As Task(Of ExchangeFileSendResult)
        If Not FeaturesOffered(session) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.UnsupportedByServer)
        End If
        If filePaths Is Nothing OrElse filePaths.Count < 1 OrElse filePaths.Count > ExchangeWire.MaxFileTransferFiles Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.Protocol, refusalReason:="bad-message")
        End If

        Dim ownDeviceId As String = session.ConnectionOptions.Credentials.DeviceId
        If String.Equals(targetDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TargetNotEligible, refusalReason:="no-receiver")
        End If
        Dim targetRec As ExchangeDeviceRecord = session.Model.Snapshot().Devices.FirstOrDefault(
            Function(d) String.Equals(d.DeviceId, targetDeviceId, StringComparison.Ordinal))
        Dim trustedKem As String = session.Sealed.ManualTrustedKeyOf(targetDeviceId)
        If targetRec Is Nothing OrElse targetRec.Roles Is Nothing OrElse
           Not targetRec.Roles.Contains(ExchangeWire.RoleFileInbox) OrElse
           Not targetRec.HasCapability(ExchangeSealedNames.CapabilityE2e) OrElse
           String.IsNullOrEmpty(trustedKem) Then
            Return New ExchangeFileSendResult(ExchangeFileSendOutcome.TargetNotEligible, refusal:=ExchangeRefusal.NoReceiver, refusalReason:="no-receiver")
        End If

        Dim ownKey As ExchangeDeviceKey = keys.TryLoad(ownDeviceId)
        If ownKey Is Nothing Then Return New ExchangeFileSendResult(ExchangeFileSendOutcome.MissingOwnKey)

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
                log?.Invoke("Exchange: file " & ExchangeIds.ForLog(transferId) & " stored (" & manifest.Files.Count.ToString(CultureInfo.InvariantCulture) & " file(s))")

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
            If contentKey IsNot Nothing Then Array.Clear(contentKey, 0, contentKey.Length)
            For Each s As Stream In streams
                Try : s.Dispose() : Catch : End Try
            Next
            ownKey.Dispose()
        End Try
    End Function

    Private Shared Async Function WaitForFileDeliveryAsync(session As ExchangeControlSession, transferId As String,
                                                    waiterTcs As TaskCompletionSource(Of String),
                                                    timeoutSeconds As Integer, ct As CancellationToken) As Task(Of String)
        Dim boundMs As Long = CLng(Math.Max(1, timeoutSeconds)) * 1000L
        Dim deadlineMs As Long = ExchangeCompat.TickCount64 + boundMs
        While Not ct.IsCancellationRequested
            If waiterTcs.Task.IsCompleted Then
                Return Await waiterTcs.Task.ConfigureAwait(False)
            End If
            Dim remainingMs As Long = deadlineMs - ExchangeCompat.TickCount64
            If remainingMs <= 0L Then Return ""
            Dim stepMs As Integer = CInt(Math.Min(CLng(StatePollIntervalMs), remainingMs))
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
                                                                   RequestTimeoutMs, ct).ConfigureAwait(False)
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

    Friend Shared Async Function ReadFileReplyAsync(reader As ExchangeFrameReader, ct As CancellationToken) As Task(Of ExchangeEnvelope)
        Using linked As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
            linked.CancelAfter(IdleMs)
            Return Await ExchangeSessions.ReadKnownAsync(reader, linked.Token).ConfigureAwait(False)
        End Using
    End Function

    Private Shared Function BuildFileManifest(transferId As String, filePaths As IReadOnlyList(Of String),
                                              streams As List(Of Stream), ByRef clearTotal As Long) As ExchangeFileManifest
        Dim entries As New List(Of ExchangeFileManifestEntry)(filePaths.Count)
        clearTotal = 0L
        For Each pathText As String In filePaths
            Dim fs As New FileStream(pathText, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, CopyBufferBytes, FileOptions.SequentialScan)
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

End Class
#End If
