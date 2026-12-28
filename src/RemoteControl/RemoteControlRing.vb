#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json

' REMOTE-CONTROL 0.6 rule 12: the ring of handled requests, per controller, with the answer each was given.
'
' An entry is written BEFORE its verb runs (state Running) and completed after, and it is kept until the request's own
' issuedAt + ttlSeconds + 300 seconds has passed by the target's clock - the moment from which the time check refuses the
' request anyway. It is never dropped earlier, also not when it was handled long before its issuedAt, and a full ring
' answers busy instead of dropping a live entry. The ring is meant to live on disk so a restart does not reopen it: the
' file I/O itself is IRemoteControlRingStorage, supplied by the binding (and it should protect the file: an answer can
' hold the data of a verb). The class is thread-safe; every mutation is persisted inside the lock, so the stored text
' is always a state the ring really had.

Public Enum RemoteControlRingState
    ''' <summary>Written before the verb runs. An entry still Running after a restart is a verb whose end was never recorded:
    ''' the request is not run again and a repeat of it is answered busy.</summary>
    Running = 0
    Completed = 1
End Enum

''' <summary>One handled request. Immutable.</summary>
Public NotInheritable Class RemoteControlRingEntry

    Public ReadOnly Property ControllerDeviceId As String
    Public ReadOnly Property RequestId As String
    Public ReadOnly Property IssuedAt As DateTimeOffset
    Public ReadOnly Property TtlSeconds As Integer
    Public ReadOnly Property State As RemoteControlRingState

    ''' <summary>The stored answer; Nothing while the entry is Running.</summary>
    Public ReadOnly Property Answer As RemoteControlAnswer

    Public Sub New(controllerDeviceId As String, requestId As String, issuedAt As DateTimeOffset, ttlSeconds As Integer, state As RemoteControlRingState, answer As RemoteControlAnswer)
        Me.ControllerDeviceId = If(controllerDeviceId, String.Empty)
        Me.RequestId = If(requestId, String.Empty)
        Me.IssuedAt = issuedAt
        Me.TtlSeconds = ttlSeconds
        Me.State = state
        Me.Answer = answer
    End Sub

    ''' <summary>The moment the entry may go: issuedAt + ttlSeconds + 300 seconds.</summary>
    Public ReadOnly Property KeepUntil As DateTimeOffset
        Get
            Return RemoteControlTime.KeepUntil(IssuedAt, TtlSeconds)
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlRingEntry)
    End Function

End Class

''' <summary>What the judge reads of the ring: a pure lookup.</summary>
Public Interface IRemoteControlRingReader
    ''' <summary>The live entry of that controller and request id, or Nothing. An entry whose keep time is earlier than
    ''' <paramref name="now"/> is not live. Reading changes nothing.</summary>
    Function TryGet(controllerDeviceId As String, requestId As String, now As DateTimeOffset) As RemoteControlRingEntry
End Interface

''' <summary>The file side of the ring (the binding's): the whole snapshot as text.</summary>
Public Interface IRemoteControlRingStorage
    ''' <summary>The stored snapshot, or Nothing when there is none.</summary>
    Function Read() As String
    ''' <summary>Replaces the stored snapshot. May throw IOException or UnauthorizedAccessException; the ring then refuses to
    ''' run the request (a request that cannot be remembered is not run).</summary>
    Sub Write(snapshot As String)
End Interface

Public NotInheritable Class MemoryRemoteControlRingStorage
    Implements IRemoteControlRingStorage

    Private _text As String
    Private _writeCount As Integer

    ''' <summary>When True every Write throws an IOException (a test of a disk that is full or gone).</summary>
    Public Property FailWrites As Boolean

    Public ReadOnly Property WriteCount As Integer
        Get
            Return _writeCount
        End Get
    End Property

    Public Property Text As String
        Get
            Return _text
        End Get
        Set(value As String)
            _text = value
        End Set
    End Property

    Public Function Read() As String Implements IRemoteControlRingStorage.Read
        Return _text
    End Function

    Public Sub Write(snapshot As String) Implements IRemoteControlRingStorage.Write
        If FailWrites Then Throw New IOException("The ring storage is not writable.")
        _text = snapshot
        _writeCount += 1
    End Sub

End Class

Public Enum RemoteControlRingBegin
    ''' <summary>The Running entry is written (and persisted): the verb may run.</summary>
    Started = 0
    ''' <summary>The request id is already in the ring: answer from it, do not run.</summary>
    Exists = 1
    ''' <summary>The ring is at capacity with live entries: answer busy (rule 12), do not run.</summary>
    Full = 2
    ''' <summary>The entry could not be persisted: do not run, answer failed.</summary>
    StorageFailed = 3
End Enum

Public NotInheritable Class RemoteControlRing
    Implements IRemoteControlRingReader

    Private ReadOnly _lock As New Object()
    Private ReadOnly _entries As New Dictionary(Of String, RemoteControlRingEntry)(StringComparer.Ordinal)
    Private ReadOnly _order As New List(Of String)()
    Private ReadOnly _storage As IRemoteControlRingStorage
    Private ReadOnly _capacity As Integer
    Private _storageReadable As Boolean = True

    Public Sub New(storage As IRemoteControlRingStorage, Optional capacity As Integer = RemoteControlLimits.DefaultRingCapacity)
        _storage = storage
        _capacity = Math.Max(1, capacity)
    End Sub

    Public ReadOnly Property Capacity As Integer
        Get
            Return _capacity
        End Get
    End Property

    Public ReadOnly Property Count As Integer
        Get
            SyncLock _lock
                Return _entries.Count
            End SyncLock
        End Get
    End Property

    Private Shared Function KeyOf(controllerDeviceId As String, requestId As String) As String
        Dim controller As String = If(controllerDeviceId, String.Empty)
        Return controller.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) & ":" & controller & If(requestId, String.Empty)
    End Function

    ''' <summary>Reads the stored snapshot and drops expired entries. An unreadable snapshot disables writes
    ''' and verb execution until a subsequent load succeeds.</summary>
    Public Function Load(now As DateTimeOffset) As Boolean
        SyncLock _lock
            _entries.Clear()
            _order.Clear()
            _storageReadable = True
            If _storage Is Nothing Then Return True
            Dim text As String = Nothing
            Try
                text = _storage.Read()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                _storageReadable = False
                Return False
            End Try
            If text Is Nothing Then Return True
            Dim loaded As List(Of RemoteControlRingEntry) = Nothing
            _storageReadable = TryParseSnapshot(text, loaded)
            If Not _storageReadable Then Return False
            For Each entry As RemoteControlRingEntry In loaded
                If entry.KeepUntil >= now Then Add(entry)
            Next
            Return True
        End SyncLock
    End Function

    Public Function TryGet(controllerDeviceId As String, requestId As String, now As DateTimeOffset) As RemoteControlRingEntry Implements IRemoteControlRingReader.TryGet
        SyncLock _lock
            Dim entry As RemoteControlRingEntry = Nothing
            If _entries.TryGetValue(KeyOf(controllerDeviceId, requestId), entry) AndAlso entry.KeepUntil >= now Then Return entry
            Return Nothing
        End SyncLock
    End Function

    ''' <summary>Drops every entry whose keep time is earlier than now. Returns how many went.</summary>
    Public Function Prune(now As DateTimeOffset) As Integer
        SyncLock _lock
            Return PruneLocked(now)
        End SyncLock
    End Function

    ''' <summary>Writes the Running entry of a request BEFORE its verb runs. Started means the entry is on disk and the verb may
    ''' run; every other value means it must not.</summary>
    Public Function Begin(controllerDeviceId As String, requestId As String, issuedAt As DateTimeOffset, ttlSeconds As Integer, now As DateTimeOffset) As RemoteControlRingBegin
        SyncLock _lock
            If Not _storageReadable Then Return RemoteControlRingBegin.StorageFailed
            PruneLocked(now)
            If _entries.ContainsKey(KeyOf(controllerDeviceId, requestId)) Then Return RemoteControlRingBegin.Exists
            If _entries.Count >= _capacity Then Return RemoteControlRingBegin.Full
            Dim entry As New RemoteControlRingEntry(controllerDeviceId, requestId, issuedAt, ttlSeconds, RemoteControlRingState.Running, Nothing)
            Add(entry)
            If Not Persist() Then
                Remove(entry)
                Return RemoteControlRingBegin.StorageFailed
            End If
            Return RemoteControlRingBegin.Started
        End SyncLock
    End Function

    ''' <summary>Stores the answer of a request whose verb ended, or of a request that was refused after the ring was told of it.
    ''' Creates the entry when there is none (a refusal needs no Running step: nothing ran). False when the storage
    ''' failed; the answer is then held in memory only.</summary>
    Public Function Complete(controllerDeviceId As String, requestId As String, issuedAt As DateTimeOffset, ttlSeconds As Integer, answer As RemoteControlAnswer) As Boolean
        If answer Is Nothing Then Throw New ArgumentNullException(NameOf(answer))
        SyncLock _lock
            If Not _storageReadable Then Return False
            Dim key As String = KeyOf(controllerDeviceId, requestId)
            Dim existing As RemoteControlRingEntry = Nothing
            Dim completed As New RemoteControlRingEntry(controllerDeviceId, requestId, issuedAt, ttlSeconds, RemoteControlRingState.Completed, answer)
            If _entries.TryGetValue(key, existing) Then
                _entries(key) = completed
            Else
                If _entries.Count >= _capacity Then Return False
                Add(completed)
            End If
            Return Persist()
        End SyncLock
    End Function

    Public Function RememberRefusal(controllerDeviceId As String, requestId As String, issuedAt As DateTimeOffset,
                                    ttlSeconds As Integer, answer As RemoteControlAnswer, now As DateTimeOffset) As Boolean
        SyncLock _lock
            If Not _storageReadable Then Return False
            PruneLocked(now)
            ' Keep the first answer (or the running marker) even if permissions changed on a retransmission.
            If _entries.ContainsKey(KeyOf(controllerDeviceId, requestId)) OrElse
                RemoteControlTime.IsExpired(issuedAt, ttlSeconds, now) Then Return True
            Return Complete(controllerDeviceId, requestId, issuedAt, ttlSeconds, answer)
        End SyncLock
    End Function

    Public Function Entries() As IReadOnlyList(Of RemoteControlRingEntry)
        SyncLock _lock
            Dim list As New List(Of RemoteControlRingEntry)()
            For Each key As String In _order
                list.Add(_entries(key))
            Next
            Return list.AsReadOnly()
        End SyncLock
    End Function

    Private Sub Add(entry As RemoteControlRingEntry)
        Dim key As String = KeyOf(entry.ControllerDeviceId, entry.RequestId)
        If Not _entries.ContainsKey(key) Then _order.Add(key)
        _entries(key) = entry
    End Sub

    Private Sub Remove(entry As RemoteControlRingEntry)
        Dim key As String = KeyOf(entry.ControllerDeviceId, entry.RequestId)
        _entries.Remove(key)
        _order.Remove(key)
    End Sub

    Private Function PruneLocked(now As DateTimeOffset) As Integer
        Dim gone As New List(Of String)()
        For Each pair As KeyValuePair(Of String, RemoteControlRingEntry) In _entries
            If pair.Value.KeepUntil < now Then gone.Add(pair.Key)
        Next
        For Each key As String In gone
            _entries.Remove(key)
            _order.Remove(key)
        Next
        Return gone.Count
    End Function

    Private Function Persist() As Boolean
        If _storage Is Nothing Then Return True
        Try
            _storage.Write(SnapshotLocked())
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    ''' <summary>The JSON snapshot of the ring: {"v":1,"entries":[{c,r,s,i,t,a?}]}, oldest first.</summary>
    Public Function ToJson() As String
        SyncLock _lock
            Return SnapshotLocked()
        End SyncLock
    End Function

    Private Function SnapshotLocked() As String
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                writer.WriteStartArray("entries")
                For Each key As String In _order
                    Dim entry As RemoteControlRingEntry = _entries(key)
                    writer.WriteStartObject()
                    writer.WriteString("c", entry.ControllerDeviceId)
                    writer.WriteString("r", entry.RequestId)
                    writer.WriteString("s", If(entry.State = RemoteControlRingState.Completed, "done", "running"))
                    writer.WriteString("i", RemoteControlTime.Format(entry.IssuedAt))
                    writer.WriteNumber("t", entry.TtlSeconds)
                    If entry.Answer IsNot Nothing Then writer.WriteString("a", entry.Answer.ToClearJson())
                    writer.WriteEndObject()
                Next
                writer.WriteEndArray()
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    Private Shared Function TryParseSnapshot(text As String, ByRef entries As List(Of RemoteControlRingEntry)) As Boolean
        entries = Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(text)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim v As JsonElement = Nothing
                Dim vNumber As Integer
                If Not root.TryGetProperty("v", v) OrElse v.ValueKind <> JsonValueKind.Number OrElse Not v.TryGetInt32(vNumber) OrElse vNumber <> 1 Then Return False
                Dim array As JsonElement = Nothing
                If Not root.TryGetProperty("entries", array) OrElse array.ValueKind <> JsonValueKind.Array Then Return False
                Dim list As New List(Of RemoteControlRingEntry)()
                For Each item As JsonElement In array.EnumerateArray()
                    Dim entry As RemoteControlRingEntry = ReadEntry(item)
                    If entry Is Nothing Then Return False
                    list.Add(entry)
                Next
                entries = list
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Shared Function ReadEntry(item As JsonElement) As RemoteControlRingEntry
        If item.ValueKind <> JsonValueKind.Object Then Return Nothing
        Dim controller As String = ReadString(item, "c")
        Dim requestId As String = ReadString(item, "r")
        Dim state As String = ReadString(item, "s")
        Dim issuedText As String = ReadString(item, "i")
        Dim ttlElement As JsonElement = Nothing
        Dim ttl As Integer
        Dim issuedAt As DateTimeOffset
        If controller Is Nothing OrElse requestId Is Nothing OrElse state Is Nothing Then Return Nothing
        If Not RemoteControlTime.TryParse(issuedText, issuedAt) Then Return Nothing
        If Not item.TryGetProperty("t", ttlElement) OrElse ttlElement.ValueKind <> JsonValueKind.Number OrElse Not ttlElement.TryGetInt32(ttl) Then Return Nothing
        If String.Equals(state, "running", StringComparison.Ordinal) Then
            Return New RemoteControlRingEntry(controller, requestId, issuedAt, ttl, RemoteControlRingState.Running, Nothing)
        End If
        If Not String.Equals(state, "done", StringComparison.Ordinal) Then Return Nothing
        Dim answer As RemoteControlAnswer = Nothing
        If Not RemoteControlAnswer.TryParse(ReadString(item, "a"), answer) Then Return Nothing
        Return New RemoteControlRingEntry(controller, requestId, issuedAt, ttl, RemoteControlRingState.Completed, answer)
    End Function

    Private Shared Function ReadString(item As JsonElement, name As String) As String
        Dim element As JsonElement = Nothing
        If item.TryGetProperty(name, element) AndAlso element.ValueKind = JsonValueKind.String Then Return element.GetString()
        Return Nothing
    End Function

End Class
#End If
