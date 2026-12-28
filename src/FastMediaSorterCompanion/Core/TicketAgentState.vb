Option Strict On

Imports System.IO
Imports System.Text.Json

' Ticket FMSWIN-0389, DEVICE-EXCHANGE 1.21 item GM: the small per-entry state the ticket receiver keeps between sessions, in ONE
' JSON file `ticket-receiver.json` beside the entry's device token (the folder the agent hands in: the same place its other
' non-secret per-entry files live). It holds no secret, no file name and no ticket text:
'
'   - `deviceId`        the device this state belongs to; a file written for another device id counts as empty;
'   - `roleDeclared`    what the last successful `enroll` of this device declared for the role `ticket-inbox`;
'   - `projectsSha256`  an opaque mark of the last published `projects.json` (the caller may fold the trusted recipient set into
'                       it: the projects are republished when either changes);
'   - `pending`         the packets acknowledged whose verdict (`ticket-result`) has not been sent yet: packetId, the sender's
'                       device id (the verdict box is addressed to it alone) and the acknowledgement time. An entry is dropped
'                       7 days after its acknowledgement (the server keeps its own records no longer than that);
'   - `attempts`        the packets whose fetch or deposit failed: packetId, how many times, and the time before which the packet
'                       is not fetched again (a back-off of 2, 5, 15, 60 minutes, then 6 hours). Dropped 7 days after the last failure.
' Reading creates no file and no folder. A write is atomic: a temporary file in the same folder, then a replacing move.
'
' "Unreadable" is not "empty": a file that cannot be read right now (a sharing violation, a denied read) is never replaced by a
' writer, so the pending verdicts it holds survive a moment of an antivirus or backup tool holding it. A file that IS read and is
' corrupt (not JSON, not an object, no device id, over the size cap) is moved aside to `ticket-receiver.json.bad` by the first
' writer, and a fresh file starts. A file for another device id counts as empty and is replaced.

Friend NotInheritable Class TicketPendingVerdict

    Public ReadOnly PacketId As String
    Public ReadOnly SenderDeviceId As String
    ''' <summary>The receiver's clock when it acknowledged the packet, epoch milliseconds.</summary>
    Public ReadOnly AckAtEpochMs As Long

    Public Sub New(packetId As String, senderDeviceId As String, ackAtEpochMs As Long)
        Me.PacketId = packetId
        Me.SenderDeviceId = senderDeviceId
        Me.AckAtEpochMs = ackAtEpochMs
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(TicketPendingVerdict)
    End Function

End Class

Friend NotInheritable Class TicketAgentState

    Friend Const FileName As String = "ticket-receiver.json"
    ''' <summary>The name a corrupt state file is moved to (an older one of that name is replaced).</summary>
    Friend Const BadSuffix As String = ".bad"
    ''' <summary>A pending verdict is dropped this long after its acknowledgement: 7 days. A failed-attempt entry is dropped this long after the last failure.</summary>
    Friend Const PendingKeepMs As Long = 7L * 24L * 3600L * 1000L
    ''' <summary>A bound on the list, so a stale file cannot grow without end.</summary>
    Friend Const MaxPending As Integer = 2000
    ''' <summary>A bound on the failed-attempt list (the oldest failure goes first).</summary>
    Friend Const MaxAttempts As Integer = 500
    Private Const MaxAttemptCount As Integer = 1000
    Private Const MaxFileBytes As Long = 4L * 1024L * 1024L

    ''' <summary>The wait after the first, second, third .. failure of one packet, in minutes; the last step repeats (every 6 hours).</summary>
    Private Shared ReadOnly BackoffMinutes As Integer() = {2, 5, 15, 60, 360}

    Private Class Attempt
        Public ReadOnly PacketId As String
        Public ReadOnly Count As Integer
        Public ReadOnly NotBeforeEpochMs As Long
        Public ReadOnly LastAtEpochMs As Long

        Public Sub New(packetId As String, count As Integer, notBeforeEpochMs As Long, lastAtEpochMs As Long)
            Me.PacketId = packetId
            Me.Count = count
            Me.NotBeforeEpochMs = notBeforeEpochMs
            Me.LastAtEpochMs = lastAtEpochMs
        End Sub
    End Class

    Private Class Snapshot
        Public RoleDeclared As Boolean
        Public ProjectsSha256 As String = ""
        Public ReadOnly Pending As New List(Of TicketPendingVerdict)
        Public ReadOnly Attempts As New List(Of Attempt)
        ''' <summary>The file exists but could not be read (or a corrupt one could not be moved aside): a writer must not Save.</summary>
        Public Unreadable As Boolean
    End Class

    Private ReadOnly _folder As String
    Private ReadOnly _deviceId As String
    Private ReadOnly _gate As New Object()

    ''' <summary>Called with the number of owed verdicts dropped when the list reached <see cref="MaxPending"/> and the oldest entries were
    ''' discarded to make room (after the file was written, outside the state's lock). The agent logs the count; nothing else is handed over.</summary>
    Friend Property PendingDropped As Action(Of Integer)

    ''' <param name="folder">The entry's folder (beside the device token). Created at the first write, never by a read.</param>
    ''' <param name="deviceId">The device this state is for.</param>
    Public Sub New(folder As String, deviceId As String)
        _folder = folder
        _deviceId = deviceId
    End Sub

    Private ReadOnly Property Usable As Boolean
        Get
            Return Not String.IsNullOrEmpty(_folder) AndAlso Not String.IsNullOrEmpty(_deviceId)
        End Get
    End Property

    Friend ReadOnly Property FilePath As String
        Get
            Return If(Usable, Path.Combine(_folder, FileName), "")
        End Get
    End Property

    ''' <summary>The wait after the <paramref name="attempt"/>-th failure of one packet (1 = the first): 2, 5, 15, 60 minutes, then 6 hours each time.</summary>
    Friend Shared Function BackoffMs(attempt As Integer) As Long
        Dim index As Integer = Math.Min(Math.Max(attempt, 1), BackoffMinutes.Length) - 1
        Return CLng(BackoffMinutes(index)) * 60000L
    End Function

    ' --------------------------------------------------------------------------------------------- the questions

    ''' <summary>What the last successful `enroll` declared for the ticket role.</summary>
    Public Function RoleDeclared() As Boolean
        SyncLock _gate
            Return Load(False).RoleDeclared
        End SyncLock
    End Function

    Public Sub SetRoleDeclared(declared As Boolean)
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            If s.Unreadable OrElse s.RoleDeclared = declared Then Return
            s.RoleDeclared = declared
            Save(s)
        End SyncLock
    End Sub

    ''' <summary>The mark of the last published projects, "" when none.</summary>
    Public Function ProjectsSha256() As String
        SyncLock _gate
            Return Load(False).ProjectsSha256
        End SyncLock
    End Function

    Public Sub SetProjectsSha256(mark As String)
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            Dim value As String = If(mark, "")
            If s.Unreadable OrElse String.Equals(s.ProjectsSha256, value, StringComparison.Ordinal) Then Return
            s.ProjectsSha256 = value
            Save(s)
        End SyncLock
    End Sub

    ''' <summary>The pending verdicts, oldest first. Entries acknowledged 7 days ago or more are dropped first (and failed-attempt entries
    ''' 7 days after the last failure), and the file is rewritten when any was. A file that cannot be read gives an empty list and is not touched.</summary>
    Public Function Pending(nowEpochMs As Long) As IReadOnlyList(Of TicketPendingVerdict)
        SyncLock _gate
            Dim s As Snapshot = Load(False)
            Dim before As Integer = s.Pending.Count + s.Attempts.Count
            s.Pending.RemoveAll(Function(p As TicketPendingVerdict) CDec(nowEpochMs) >= CDec(p.AckAtEpochMs) + CDec(PendingKeepMs))
            PruneAttempts(s, nowEpochMs)
            If Not s.Unreadable AndAlso s.Pending.Count + s.Attempts.Count <> before Then Save(s)
            Return New List(Of TicketPendingVerdict)(s.Pending)
        End SyncLock
    End Function

    ''' <summary>Records that a packet was acknowledged (or is about to be) and its verdict is still to be sent. One entry per packetId (the
    ''' first acknowledgement time stays). False when it could not be kept: the caller must then NOT acknowledge, since an acknowledged
    ''' packet whose verdict nobody owes is never answered.</summary>
    Public Function AddPending(packetId As String, senderDeviceId As String, ackAtEpochMs As Long) As Boolean
        If Not Usable OrElse Not TicketPacket.IsValidPacketId(packetId) OrElse String.IsNullOrEmpty(senderDeviceId) Then Return False
        Dim dropped As Integer = 0
        Dim kept As Boolean = False
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            If s.Unreadable Then Return False
            For Each p As TicketPendingVerdict In s.Pending
                If String.Equals(p.PacketId, packetId, StringComparison.Ordinal) Then Return True
            Next
            s.Pending.Add(New TicketPendingVerdict(packetId, senderDeviceId, ackAtEpochMs))
            While s.Pending.Count > MaxPending
                s.Pending.RemoveAt(0)
                dropped += 1
            End While
            kept = Save(s)
        End SyncLock
        If kept AndAlso dropped > 0 Then
            Dim notify As Action(Of Integer) = PendingDropped
            If notify IsNot Nothing Then notify.Invoke(dropped)
        End If
        Return kept
    End Function

    ''' <summary>The verdict was sent (or can never be): the entry goes.</summary>
    Public Sub RemovePending(packetId As String)
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            If s.Unreadable Then Return
            If s.Pending.RemoveAll(Function(p As TicketPendingVerdict) String.Equals(p.PacketId, packetId, StringComparison.Ordinal)) > 0 Then Save(s)
        End SyncLock
    End Sub

    ' --------------------------------------------------------------------------------------------- failed attempts

    ''' <summary>True while the packet failed lately and its back-off has not run out: it is not fetched. A packet with no entry, or a clock
    ''' that went back so far that the entry lies further ahead than the longest back-off, is not held back.</summary>
    Public Function IsBackedOff(packetId As String, nowEpochMs As Long) As Boolean
        SyncLock _gate
            Dim s As Snapshot = Load(False)
            Dim index As Integer = IndexOfAttempt(s, packetId)
            If index < 0 Then Return False
            Dim ahead As Decimal = CDec(s.Attempts(index).NotBeforeEpochMs) - CDec(nowEpochMs)
            Return ahead > 0D AndAlso ahead <= CDec(BackoffMs(Integer.MaxValue))
        End SyncLock
    End Function

    ''' <summary>A fetch or a deposit of the packet failed: counts it and sets the time before which it is not fetched again
    ''' (<see cref="BackoffMs"/>). The number of failures so far, or 0 when it could not be recorded (the packet is then tried again at the next tick).</summary>
    Public Function NoteFailure(packetId As String, nowEpochMs As Long) As Integer
        If Not Usable OrElse Not TicketPacket.IsValidPacketId(packetId) Then Return 0
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            If s.Unreadable Then Return 0
            PruneAttempts(s, nowEpochMs)
            Dim count As Integer = 1
            Dim index As Integer = IndexOfAttempt(s, packetId)
            If index >= 0 Then
                count = Math.Min(s.Attempts(index).Count + 1, MaxAttemptCount)
                s.Attempts.RemoveAt(index)
            End If
            s.Attempts.Add(New Attempt(packetId, count, nowEpochMs + BackoffMs(count), nowEpochMs))
            While s.Attempts.Count > MaxAttempts
                s.Attempts.RemoveAt(0)
            End While
            Return If(Save(s), count, 0)
        End SyncLock
    End Function

    ''' <summary>The packet left the queue (acknowledged): its failure count goes.</summary>
    Public Sub ClearAttempt(packetId As String)
        SyncLock _gate
            Dim s As Snapshot = Load(True)
            If s.Unreadable Then Return
            Dim index As Integer = IndexOfAttempt(s, packetId)
            If index < 0 Then Return
            s.Attempts.RemoveAt(index)
            Save(s)
        End SyncLock
    End Sub

    Private Shared Function IndexOfAttempt(s As Snapshot, packetId As String) As Integer
        For i As Integer = 0 To s.Attempts.Count - 1
            If String.Equals(s.Attempts(i).PacketId, packetId, StringComparison.Ordinal) Then Return i
        Next
        Return -1
    End Function

    Private Shared Sub PruneAttempts(s As Snapshot, nowEpochMs As Long)
        s.Attempts.RemoveAll(Function(a As Attempt) CDec(nowEpochMs) >= CDec(a.LastAtEpochMs) + CDec(PendingKeepMs))
    End Sub

    ''' <summary>The entry was left or the account removed: nothing about it is kept.</summary>
    Public Sub Forget()
        If Not Usable Then Return
        SyncLock _gate
            For Each candidate As String In New String() {FilePath, FilePath & BadSuffix, FilePath & ".tmp"}
                Try
                    If File.Exists(candidate) Then File.Delete(candidate)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                End Try
            Next
        End SyncLock
    End Sub

    ' --------------------------------------------------------------------------------------------- the file

    ''' <param name="forWrite">The caller will save what it changes: a corrupt file is then moved aside to `.bad` first. A reader never
    ''' creates a file, so it only sees an empty snapshot for a corrupt one.</param>
    Private Function Load(forWrite As Boolean) As Snapshot
        Dim s As New Snapshot()
        If Not Usable Then Return s
        Dim bytes As Byte() = Nothing
        Try
            Dim info As New FileInfo(FilePath)
            If Not info.Exists OrElse info.Length = 0L Then Return s
            If info.Length > MaxFileBytes Then Return Corrupt(forWrite)
            bytes = File.ReadAllBytes(FilePath)
        Catch ex As FileNotFoundException
            Return s
        Catch ex As DirectoryNotFoundException
            Return s
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' a file that is there but cannot be read now is not an empty one: no writer may replace what it could not read
            s.Unreadable = True
            Return s
        End Try
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Corrupt(forWrite)
                Dim id As JsonElement = Nothing
                If Not root.TryGetProperty("deviceId", id) OrElse id.ValueKind <> JsonValueKind.String Then Return Corrupt(forWrite)
                ' written for another device id: counts as empty (and is replaced by the first write)
                If Not String.Equals(id.GetString(), _deviceId, StringComparison.Ordinal) Then Return s
                Dim flag As JsonElement = Nothing
                If root.TryGetProperty("roleDeclared", flag) AndAlso flag.ValueKind = JsonValueKind.True Then s.RoleDeclared = True
                Dim mark As JsonElement = Nothing
                If root.TryGetProperty("projectsSha256", mark) AndAlso mark.ValueKind = JsonValueKind.String Then s.ProjectsSha256 = If(mark.GetString(), "")
                Dim list As JsonElement = Nothing
                If root.TryGetProperty("pending", list) AndAlso list.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In list.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim pid As JsonElement = Nothing
                        Dim sender As JsonElement = Nothing
                        Dim ack As JsonElement = Nothing
                        Dim at As Long
                        If Not item.TryGetProperty("packetId", pid) OrElse pid.ValueKind <> JsonValueKind.String Then Continue For
                        If Not item.TryGetProperty("senderDeviceId", sender) OrElse sender.ValueKind <> JsonValueKind.String Then Continue For
                        If Not item.TryGetProperty("ackAtEpochMs", ack) OrElse ack.ValueKind <> JsonValueKind.Number OrElse Not ack.TryGetInt64(at) Then Continue For
                        If Not TicketPacket.IsValidPacketId(pid.GetString()) OrElse String.IsNullOrEmpty(sender.GetString()) Then Continue For
                        s.Pending.Add(New TicketPendingVerdict(pid.GetString(), sender.GetString(), at))
                    Next
                End If
                Dim tries As JsonElement = Nothing
                If root.TryGetProperty("attempts", tries) AndAlso tries.ValueKind = JsonValueKind.Array Then
                    For Each item As JsonElement In tries.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim pid As JsonElement = Nothing
                        Dim count As JsonElement = Nothing
                        Dim notBefore As JsonElement = Nothing
                        Dim lastAt As JsonElement = Nothing
                        Dim n As Integer
                        Dim nb As Long
                        Dim la As Long
                        If Not item.TryGetProperty("packetId", pid) OrElse pid.ValueKind <> JsonValueKind.String Then Continue For
                        If Not item.TryGetProperty("count", count) OrElse count.ValueKind <> JsonValueKind.Number OrElse Not count.TryGetInt32(n) OrElse n < 1 Then Continue For
                        If Not item.TryGetProperty("notBeforeEpochMs", notBefore) OrElse notBefore.ValueKind <> JsonValueKind.Number OrElse Not notBefore.TryGetInt64(nb) Then Continue For
                        If Not item.TryGetProperty("lastAtEpochMs", lastAt) OrElse lastAt.ValueKind <> JsonValueKind.Number OrElse Not lastAt.TryGetInt64(la) Then Continue For
                        If Not TicketPacket.IsValidPacketId(pid.GetString()) Then Continue For
                        s.Attempts.Add(New Attempt(pid.GetString(), Math.Min(n, MaxAttemptCount), nb, la))
                    Next
                End If
            End Using
        Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidOperationException
            Return Corrupt(forWrite)
        End Try
        Return s
    End Function

    ''' <summary>The file was read and is not a state file of this shape. A writer moves it aside (replacing an older `.bad`) so a fresh
    ''' one starts; when it cannot be moved aside the snapshot is Unreadable and nothing is written over it.</summary>
    Private Function Corrupt(forWrite As Boolean) As Snapshot
        Dim s As New Snapshot()
        If Not forWrite Then Return s
        Try
            File.Move(FilePath, FilePath & BadSuffix, True)
        Catch ex As FileNotFoundException
            ' it went away meanwhile: nothing to keep
        Catch ex As DirectoryNotFoundException
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            s.Unreadable = True
        End Try
        Return s
    End Function

    Private Function Save(s As Snapshot) As Boolean
        If Not Usable Then Return False
        Dim temp As String = FilePath & ".tmp"
        Try
            Directory.CreateDirectory(_folder)
            Using ms As New MemoryStream()
                Using w As New Utf8JsonWriter(ms, New JsonWriterOptions With {.Indented = True})
                    w.WriteStartObject()
                    w.WriteNumber("schemaVersion", 1)
                    w.WriteString("deviceId", _deviceId)
                    w.WriteBoolean("roleDeclared", s.RoleDeclared)
                    w.WriteString("projectsSha256", s.ProjectsSha256)
                    w.WriteStartArray("pending")
                    For Each p As TicketPendingVerdict In s.Pending
                        w.WriteStartObject()
                        w.WriteString("packetId", p.PacketId)
                        w.WriteString("senderDeviceId", p.SenderDeviceId)
                        w.WriteNumber("ackAtEpochMs", p.AckAtEpochMs)
                        w.WriteEndObject()
                    Next
                    w.WriteEndArray()
                    w.WriteStartArray("attempts")
                    For Each a As Attempt In s.Attempts
                        w.WriteStartObject()
                        w.WriteString("packetId", a.PacketId)
                        w.WriteNumber("count", a.Count)
                        w.WriteNumber("notBeforeEpochMs", a.NotBeforeEpochMs)
                        w.WriteNumber("lastAtEpochMs", a.LastAtEpochMs)
                        w.WriteEndObject()
                    Next
                    w.WriteEndArray()
                    w.WriteEndObject()
                End Using
                Dim bytes As Byte() = ms.ToArray()
                Sza.AtomicFile.AtomicFile.Replace(FilePath, temp,
                    Sub(stream As FileStream)
                        stream.Write(bytes, 0, bytes.Length)
                    End Sub)
            End Using
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Exchange agent: the ticket state could not be written: " & ex.GetType().Name)
            Return False
        End Try
    End Function

End Class
