Option Strict On

Imports System.IO
Imports System.Security.Cryptography

' Ticket FMSWIN-0389, DEVICE-EXCHANGE 1.21 item GM: the deposit of a received ticket packet into the inbox root, as the first
' deployment's folder writer does (items FC and FD): `new/<packetId>/`, payload files first, `manifest.json` LAST, so the
' existing listener files it. It never files a ticket and never executes anything in the packet.
'
' How, in one place:
'   - Inbox layout (item FD): new/ processing/ done/ failed/ and projects.json under the inbox root. A packetId that already has
'     a folder in any of the four is NOT overwritten: the answer is AlreadyPresent and the caller acknowledges without a deposit
'     (the listener's `DedupHit` covers the same packet arriving by two paths).
'   - The packet is staged inside `new/<packetId>/` itself, because that is the one place the listener already ignores until a
'     `manifest.json` exists (the phone writes its own packets in the same order). Every payload file is written under
'     `<name>.fmspart`, and the manifest into `manifest.json.fmspart`, which is created FIRST and is the mark of a folder this
'     receiver made: a crashed run's folder (no manifest.json, that mark present) is recognised and redone, anything else
'     already in `new/<packetId>` is someone else's and is never touched.
'   - The sealed bytes are opened segment by segment (item DN); the clear bytes are split by `files` and `manifestSize`; each file
'     is hashed while it is written; every size and SHA-256 and the manifest's are compared BEFORE anything is placed. One
'     difference, a failed tag, a missing last segment or a stray byte: the folder this run created is deleted, nothing is
'     placed, and the refusal name of item FC comes back.
'   - Placement: each `<name>.fmspart` is renamed to `<name>`, then `manifest.json.fmspart` to `manifest.json`, last. `onPlaced`
'     is told each name as it lands, so a test can see the order.
' An input/output failure (a full disk, a locked folder) is `Failed`, not a refusal: the folder this run created is deleted and
' the caller tries again at the next listing, without acknowledging.

Friend Enum TicketDepositOutcome
    ''' <summary>Every file and manifest.json are in new/&lt;packetId&gt;/; the listener will see it.</summary>
    Deposited = 0
    ''' <summary>The packetId already has a folder in new/, processing/, done/ or failed/: nothing was written.</summary>
    AlreadyPresent = 1
    ''' <summary>The packet is discarded whole (a refusal name of item FC): nothing was placed.</summary>
    Refused = 2
    ''' <summary>An input/output failure: nothing was placed, nothing remains, try again later.</summary>
    Failed = 3
End Enum

Friend NotInheritable Class TicketDepositResult

    Public ReadOnly Outcome As TicketDepositOutcome
    ''' <summary>The refusal name of item FC when Refused, else Nothing.</summary>
    Public ReadOnly Refusal As String
    Public ReadOnly Detail As String

    Public Sub New(outcome As TicketDepositOutcome, refusal As String, detail As String)
        Me.Outcome = outcome
        Me.Refusal = refusal
        Me.Detail = detail
    End Sub

    Public Overrides Function ToString() As String
        Return Outcome.ToString()
    End Function

End Class

''' <summary>Where a packetId stands in the inbox root.</summary>
Friend Enum TicketInboxState
    ''' <summary>No folder of that name in new/, processing/, done/ or failed/.</summary>
    Absent = 0
    ''' <summary>A folder exists (a deposited packet, a claimed one, a filed one, a failed one, or someone else's upload).</summary>
    Present = 1
    ''' <summary>new/&lt;packetId&gt; is a crashed deposit of this receiver: no manifest.json, its own mark present.</summary>
    Leftover = 2
End Enum

Friend NotInheritable Class TicketReceiver

    Private Sub New()
    End Sub

    Public Const NewFolder As String = "new"
    Public Const ProcessingFolder As String = "processing"
    Public Const DoneFolder As String = "done"
    Public Const FailedFolder As String = "failed"
    Public Const ProjectsFile As String = "projects.json"
    Public Const ResultFile As String = "result.json"
    Public Const ReasonFile As String = "reason.json"
    ''' <summary>A verdict or projects file larger than this is not read (the listener's own are a few hundred bytes).</summary>
    Public Const MaxSmallFileBytes As Long = 4L * 1024L * 1024L

    Private Const CopyBufferBytes As Integer = 81920

    ' --------------------------------------------------------------------------------------------- the inbox

    ''' <summary>The state of a packetId in the inbox root. Reading creates nothing.</summary>
    Public Shared Function Probe(inboxRoot As String, packetId As String) As TicketInboxState
        If String.IsNullOrEmpty(inboxRoot) OrElse Not TicketPacket.IsValidPacketId(packetId) OrElse TicketPacket.IsReservedDeviceName(packetId) Then Return TicketInboxState.Present
        For Each sub1 As String In {ProcessingFolder, DoneFolder, FailedFolder}
            If Directory.Exists(Path.Combine(inboxRoot, sub1, packetId)) Then Return TicketInboxState.Present
        Next
        Dim folder As String = Path.Combine(inboxRoot, NewFolder, packetId)
        If Not Directory.Exists(folder) Then Return TicketInboxState.Absent
        If File.Exists(Path.Combine(folder, TicketPacket.ManifestFileName)) Then Return TicketInboxState.Present
        If File.Exists(Path.Combine(folder, TicketPacket.ManifestFileName & TicketPacket.ReceiverTempSuffix)) Then Return TicketInboxState.Leftover
        Return TicketInboxState.Present
    End Function

    ''' <summary>True when the packetId already has a folder anywhere in the inbox (a crashed deposit of this receiver does not count).</summary>
    Public Shared Function IsPresent(inboxRoot As String, packetId As String) As Boolean
        Return Probe(inboxRoot, packetId) = TicketInboxState.Present
    End Function

    ''' <summary>The verdict the listener wrote for a packet: `done/&lt;id&gt;/result.json`, else `failed/&lt;id&gt;/reason.json`. Nothing
    ''' while neither exists or is readable yet (a file still being written is read again at the next tick).</summary>
    Public Shared Function ReadVerdict(inboxRoot As String, packetId As String) As TicketVerdict
        If String.IsNullOrEmpty(inboxRoot) OrElse Not TicketPacket.IsValidPacketId(packetId) OrElse TicketPacket.IsReservedDeviceName(packetId) Then Return Nothing
        Dim result As Byte() = ReadSmallFile(Path.Combine(inboxRoot, DoneFolder, packetId, ResultFile))
        If result IsNot Nothing Then
            Dim v As TicketVerdict = TicketPacket.ReadResult(result, packetId)
            If v IsNot Nothing Then Return v
        End If
        Dim reason As Byte() = ReadSmallFile(Path.Combine(inboxRoot, FailedFolder, packetId, ReasonFile))
        If reason IsNot Nothing Then Return TicketPacket.ReadReason(reason)
        Return Nothing
    End Function

    ''' <summary>The bytes of `projects.json` in the inbox root; Nothing when it is missing, unreadable or too large.</summary>
    Public Shared Function ReadProjects(inboxRoot As String) As Byte()
        If String.IsNullOrEmpty(inboxRoot) Then Return Nothing
        Return ReadSmallFile(Path.Combine(inboxRoot, ProjectsFile))
    End Function

    Private Shared Function ReadSmallFile(path As String) As Byte()
        Try
            Dim info As New FileInfo(path)
            If Not info.Exists OrElse info.Length > MaxSmallFileBytes Then Return Nothing
            Return File.ReadAllBytes(path)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return Nothing
        End Try
    End Function

    ' --------------------------------------------------------------------------------------------- the deposit

    Private Shared Function Refused(name As String) As TicketDepositResult
        Return New TicketDepositResult(TicketDepositOutcome.Refused, name, TicketRefusal.DetailOf(name))
    End Function

    ''' <summary>Opens <paramref name="sealedSource"/> with <paramref name="valueKey"/> and deposits the packet the payload
    ''' describes into <c>new/&lt;packetId&gt;/</c> of <paramref name="inboxRoot"/>, as the file header says. The source is read from
    ''' its current position to its end and is not closed; the caller wipes the key. <paramref name="sealedSize"/> is the size
    ''' the server states: a size that is not the one the payload computes is `TotalSizeMismatch` and nothing is read.
    ''' <paramref name="onPlaced"/> is told the name of each file as it is placed, `manifest.json` last.</summary>
    Public Shared Function Deposit(inboxRoot As String, payload As TicketPayload, sealedSource As Stream, sealedSize As Long, valueKey As Byte(),
                                   Optional onPlaced As Action(Of String) = Nothing) As TicketDepositResult
        If payload Is Nothing Then Throw New ArgumentNullException(NameOf(payload))
        If sealedSource Is Nothing Then Throw New ArgumentNullException(NameOf(sealedSource))
        If valueKey Is Nothing Then Throw New ArgumentNullException(NameOf(valueKey))
        If String.IsNullOrEmpty(inboxRoot) OrElse Not Directory.Exists(inboxRoot) Then Return New TicketDepositResult(TicketDepositOutcome.Failed, Nothing, Nothing)

        Dim state As TicketInboxState = Probe(inboxRoot, payload.PacketId)
        If state = TicketInboxState.Present Then Return New TicketDepositResult(TicketDepositOutcome.AlreadyPresent, Nothing, Nothing)

        If sealedSize <> payload.SealedSize Then Return Refused(TicketRefusal.TotalSizeMismatch)
        If sealedSource.CanSeek AndAlso sealedSource.Length - sealedSource.Position <> sealedSize Then Return Refused(TicketRefusal.TotalSizeMismatch)

        Dim folder As String = Path.Combine(inboxRoot, NewFolder, payload.PacketId)
        Dim created As Boolean = False
        Dim finished As Boolean = False
        Try
            If state = TicketInboxState.Leftover Then Directory.Delete(folder, True)
            Directory.CreateDirectory(Path.Combine(inboxRoot, NewFolder))
            Directory.CreateDirectory(folder)
            Dim markPath As String = Path.Combine(folder, TicketPacket.ManifestFileName & TicketPacket.ReceiverTempSuffix)
            Using mark As New FileStream(markPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            End Using
            created = True

            Dim refusal As String = Stage(folder, markPath, payload, sealedSource, valueKey)
            If refusal IsNot Nothing Then Return Refused(refusal)

            For Each f As TicketFileEntry In payload.Files
                File.Move(Path.Combine(folder, f.Name & TicketPacket.ReceiverTempSuffix), Path.Combine(folder, f.Name))
                If onPlaced IsNot Nothing Then onPlaced(f.Name)
            Next
            File.Move(markPath, Path.Combine(folder, TicketPacket.ManifestFileName))
            If onPlaced IsNot Nothing Then onPlaced(TicketPacket.ManifestFileName)
            finished = True
            Return New TicketDepositResult(TicketDepositOutcome.Deposited, Nothing, Nothing)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return New TicketDepositResult(TicketDepositOutcome.Failed, Nothing, Nothing)
        Finally
            If created AndAlso Not finished Then DeleteFolder(folder)
        End Try
    End Function

    ''' <summary>Opens the sealed bytes and writes the temporary files; Nothing when every size and digest held and the stream
    ''' ended where the payload says, else the refusal name.</summary>
    Private Shared Function Stage(folder As String, markPath As String, payload As TicketPayload, sealedSource As Stream, valueKey As Byte()) As String
        Using opening As New ExchangeClipboardOpeningStream(sealedSource, valueKey, True)
            Try
                For Each f As TicketFileEntry In payload.Files
                    Dim refusal As String = CopyChecked(opening, Path.Combine(folder, f.Name & TicketPacket.ReceiverTempSuffix), FileMode.CreateNew, f.Size, f.Sha256, TicketRefusal.FileSizeMismatch, TicketRefusal.FileHashMismatch)
                    If refusal IsNot Nothing Then Return refusal
                Next
                Dim manifestRefusal As String = CopyChecked(opening, markPath, FileMode.Truncate, payload.ManifestSize, payload.ManifestSha256, TicketRefusal.ManifestInvalidJson, TicketRefusal.ManifestInvalidJson)
                If manifestRefusal IsNot Nothing Then Return manifestRefusal
                ' Nothing may follow the manifest, and the last segment must have opened: a stray byte or a cut tail is a discard.
                Dim extra(0) As Byte
                If opening.Read(extra, 0, 1) <> 0 Then Return TicketRefusal.TotalSizeMismatch
                If Not opening.IsComplete Then Return TicketRefusal.FileHashMismatch
                Return Nothing
            Catch ex As ExchangeSealedFailedException
                ' a tag that failed, a last segment that is missing, a segment that is malformed: nothing of it is trusted
                Return TicketRefusal.FileHashMismatch
            End Try
        End Using
    End Function

    ''' <summary>Copies exactly <paramref name="size"/> bytes of <paramref name="source"/> into a new file, hashing as it writes.</summary>
    Private Shared Function CopyChecked(source As Stream, path As String, mode As FileMode, size As Long, expectedSha256 As String, shortRefusal As String, hashRefusal As String) As String
        Using hash As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
            Using target As New FileStream(path, mode, FileAccess.Write, FileShare.None, CopyBufferBytes)
                Dim buffer(CopyBufferBytes - 1) As Byte
                Dim remaining As Long = size
                While remaining > 0
                    Dim got As Integer = source.Read(buffer, 0, CInt(Math.Min(remaining, CLng(buffer.Length))))
                    If got <= 0 Then Return shortRefusal
                    target.Write(buffer, 0, got)
                    hash.AppendData(buffer, 0, got)
                    remaining -= got
                End While
            End Using
            Dim actual As String = ExchangeClipboardSeal.Hex(hash.GetHashAndReset())
            If Not String.Equals(actual, expectedSha256, StringComparison.Ordinal) Then Return hashRefusal
        End Using
        Return Nothing
    End Function

    ''' <summary>Deletes a folder this run created; a folder that cannot be deleted now is left (the next run recognises it by its mark).</summary>
    Private Shared Sub DeleteFolder(folder As String)
        Try
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

End Class
