#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text.Json

' REMOTE-CONTROL 0.42 (WINDOW.md 0.42 section 4a, case W39):
' Local persisted memory of known circle member device ids per entry/account.
' Plain JSON (`known-circle-members.json`) beside `sealed-trust.json`: local only, never leaves the device,
' zero secrets, zero logging of raw device ids. Pure reads (`HasMemory`, `Load`) are dormant and create no directory or file.

''' <summary>Storage seam for persisted known circle member device ids of one entry/account.</summary>
Friend Interface IExchangeCircleKnownMembersStore
    ''' <summary>True when a baseline memory exists for <paramref name="circleId"/> (even when empty). Pure read.</summary>
    Function HasMemory(circleId As String) As Boolean
    ''' <summary>Returns remembered device ids for <paramref name="circleId"/>, or empty when absent or mismatched. Pure read.</summary>
    Function Load(circleId As String) As IReadOnlyCollection(Of String)
    ''' <summary>Saves the remembered device id set for <paramref name="circleId"/> (including an empty baseline).</summary>
    Function Save(circleId As String, memberIds As IEnumerable(Of String)) As Boolean
    ''' <summary>Removes one device id from the persisted memory while keeping the baseline marked as recorded.</summary>
    Sub Forget(deviceId As String)
    ''' <summary>Clears in-memory state and deletes the backing file if present.</summary>
    Sub Clear()
End Interface

''' <summary>In-memory known-members store for tests and non-persistent sessions.</summary>
Friend NotInheritable Class ExchangeMemoryCircleKnownMembersStore
    Implements IExchangeCircleKnownMembersStore

    Private Const MaxMembers As Integer = 4096

    Private ReadOnly _gate As New Object()
    Private _hasMemory As Boolean
    Private _circleId As String = ""
    Private ReadOnly _members As New HashSet(Of String)(StringComparer.Ordinal)

    Public Function HasMemory(circleId As String) As Boolean Implements IExchangeCircleKnownMembersStore.HasMemory
        If String.IsNullOrEmpty(circleId) Then Return False
        SyncLock _gate
            Return _hasMemory AndAlso String.Equals(_circleId, circleId, StringComparison.Ordinal)
        End SyncLock
    End Function

    Public Function Load(circleId As String) As IReadOnlyCollection(Of String) Implements IExchangeCircleKnownMembersStore.Load
        If String.IsNullOrEmpty(circleId) Then Return Array.Empty(Of String)()
        SyncLock _gate
            If Not _hasMemory OrElse Not String.Equals(_circleId, circleId, StringComparison.Ordinal) Then
                Return Array.Empty(Of String)()
            End If
            Dim copy As New List(Of String)(_members)
            Return copy.AsReadOnly()
        End SyncLock
    End Function

    Public Function Save(circleId As String, memberIds As IEnumerable(Of String)) As Boolean Implements IExchangeCircleKnownMembersStore.Save
        If String.IsNullOrEmpty(circleId) Then Return False
        SyncLock _gate
            _hasMemory = True
            _circleId = circleId
            _members.Clear()
            If memberIds IsNot Nothing Then
                For Each id As String In memberIds
                    If _members.Count >= MaxMembers Then Exit For
                    If Not String.IsNullOrWhiteSpace(id) Then _members.Add(id)
                Next
            End If
            Return True
        End SyncLock
    End Function

    Public Sub Forget(deviceId As String) Implements IExchangeCircleKnownMembersStore.Forget
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            If Not _hasMemory Then Return
            _members.Remove(deviceId)
        End SyncLock
    End Sub

    Public Sub Clear() Implements IExchangeCircleKnownMembersStore.Clear
        SyncLock _gate
            _hasMemory = False
            _circleId = ""
            _members.Clear()
        End SyncLock
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeMemoryCircleKnownMembersStore"
    End Function

End Class

''' <summary>Plain JSON known-members store (`known-circle-members.json`) beside `sealed-trust.json`.</summary>
Friend NotInheritable Class ExchangeCircleKnownMembersStore
    Implements IExchangeCircleKnownMembersStore

    Friend Const FileName As String = "known-circle-members.json"
    Private Const FormatVersion As Integer = 1
    Private Const MaxFileBytes As Integer = 1048576
    Private Const MaxMembers As Integer = 4096

    Private ReadOnly _directory As String
    Private ReadOnly _gate As New Object()
    Private _loaded As Boolean
    Private _hasMemory As Boolean
    Private _circleId As String = ""
    Private ReadOnly _members As New HashSet(Of String)(StringComparer.Ordinal)

    Public Sub New(directory As String)
        If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("directory", NameOf(directory))
        _directory = directory
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_directory, FileName)
        End Get
    End Property

    Public Function HasMemory(circleId As String) As Boolean Implements IExchangeCircleKnownMembersStore.HasMemory
        If String.IsNullOrEmpty(circleId) Then Return False
        SyncLock _gate
            EnsureLoaded()
            Return _hasMemory AndAlso String.Equals(_circleId, circleId, StringComparison.Ordinal)
        End SyncLock
    End Function

    Public Function Load(circleId As String) As IReadOnlyCollection(Of String) Implements IExchangeCircleKnownMembersStore.Load
        If String.IsNullOrEmpty(circleId) Then Return Array.Empty(Of String)()
        SyncLock _gate
            EnsureLoaded()
            If Not _hasMemory OrElse Not String.Equals(_circleId, circleId, StringComparison.Ordinal) Then
                Return Array.Empty(Of String)()
            End If
            Dim copy As New List(Of String)(_members)
            Return copy.AsReadOnly()
        End SyncLock
    End Function

    Public Function Save(circleId As String, memberIds As IEnumerable(Of String)) As Boolean Implements IExchangeCircleKnownMembersStore.Save
        If String.IsNullOrEmpty(circleId) Then Return False
        SyncLock _gate
            EnsureLoaded()
            Dim previousHasMemory As Boolean = _hasMemory
            Dim previousCircleId As String = _circleId
            Dim previousMembers As New List(Of String)(_members)

            _hasMemory = True
            _circleId = circleId
            _members.Clear()
            If memberIds IsNot Nothing Then
                For Each id As String In memberIds
                    If _members.Count >= MaxMembers Then Exit For
                    If Not String.IsNullOrWhiteSpace(id) Then _members.Add(id)
                Next
            End If
            If Write() Then Return True

            _hasMemory = previousHasMemory
            _circleId = previousCircleId
            _members.Clear()
            For Each id As String In previousMembers
                _members.Add(id)
            Next
            Return False
        End SyncLock
    End Function

    Public Sub Forget(deviceId As String) Implements IExchangeCircleKnownMembersStore.Forget
        If String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            EnsureLoaded()
            If Not _hasMemory OrElse Not _members.Contains(deviceId) Then Return
            _members.Remove(deviceId)
            If Not Write() Then _members.Add(deviceId)
        End SyncLock
    End Sub

    Public Sub Clear() Implements IExchangeCircleKnownMembersStore.Clear
        SyncLock _gate
            _loaded = True
            _hasMemory = False
            _circleId = ""
            _members.Clear()
            Try
                If File.Exists(FilePath) Then File.Delete(FilePath)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        End SyncLock
    End Sub

    Private Sub EnsureLoaded()
        If _loaded Then Return
        _loaded = True
        _hasMemory = False
        _circleId = ""
        _members.Clear()
        Dim bytes As Byte()
        Try
            If Not File.Exists(FilePath) Then Return
            Dim info As New FileInfo(FilePath)
            If info.Length > MaxFileBytes Then Return
            bytes = File.ReadAllBytes(FilePath)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return
        End Try
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return
                Dim el As JsonElement = Nothing
                Dim version As Integer = 0
                If Not root.TryGetProperty("v", el) OrElse el.ValueKind <> JsonValueKind.Number OrElse Not el.TryGetInt32(version) OrElse version <> FormatVersion Then Return
                If Not root.TryGetProperty("circleId", el) OrElse el.ValueKind <> JsonValueKind.String Then Return
                Dim circleId As String = el.GetString()
                If String.IsNullOrEmpty(circleId) Then Return
                If Not root.TryGetProperty("members", el) OrElse el.ValueKind <> JsonValueKind.Array Then Return
                Dim read As New List(Of String)()
                For Each item As JsonElement In el.EnumerateArray()
                    If read.Count >= MaxMembers Then Exit For
                    If item.ValueKind <> JsonValueKind.String Then Continue For
                    Dim id As String = item.GetString()
                    If Not String.IsNullOrWhiteSpace(id) Then read.Add(id)
                Next
                _hasMemory = True
                _circleId = circleId
                For Each id As String In read
                    _members.Add(id)
                Next
            End Using
        Catch ex As JsonException
            ' Treat damaged file as no memory so the next directory list records a clean baseline without a notice.
        End Try
    End Sub

    Private Function Write() As Boolean
        Dim writer As New ExchangeJsonWriter()
        Try
            writer.BeginObject()
            writer.Name("v")
            writer.Number(FormatVersion)
            writer.Name("circleId")
            writer.Text(_circleId)
            writer.Name("members")
            writer.BeginArray()
            Dim sorted As New List(Of String)(_members)
            sorted.Sort(StringComparer.Ordinal)
            For Each id As String In sorted
                writer.Text(id)
            Next
            writer.EndArray()
            writer.EndObject()

            Directory.CreateDirectory(_directory)
            Sza.AtomicFile.AtomicFile.WriteAllBytes(FilePath, writer.ToArray())
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ExchangeHost.Current.Log("Exchange: the known circle members file could not be written: " & ex.GetType().Name)
            Return False
        Finally
            writer.Clear()
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeCircleKnownMembersStore"
    End Function

End Class

''' <summary>Helper collecting all non-self same-circle device records (including unverified, behind, or older-build members).</summary>
Friend NotInheritable Class ExchangeCircleKnownMembers

    Private Sub New()
    End Sub

    Public Shared Function CollectSameCircleIds(snapshot As ExchangeDirectorySnapshot,
                                                ownDeviceId As String,
                                                localState As ExchangeCircleState) As IReadOnlyList(Of String)
        If snapshot Is Nothing OrElse snapshot.Devices Is Nothing OrElse localState Is Nothing OrElse String.IsNullOrEmpty(localState.CircleId) Then
            Return Array.Empty(Of String)()
        End If
        Dim removed As HashSet(Of String) = If(localState.RemovedDeviceIds Is Nothing, Nothing, New HashSet(Of String)(localState.RemovedDeviceIds, StringComparer.Ordinal))
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim result As New List(Of String)()
        For Each rec As ExchangeDeviceRecord In snapshot.Devices
            If rec Is Nothing OrElse String.IsNullOrEmpty(rec.DeviceId) Then Continue For
            If Not String.IsNullOrEmpty(ownDeviceId) AndAlso String.Equals(rec.DeviceId, ownDeviceId, StringComparison.Ordinal) Then Continue For
            If removed IsNot Nothing AndAlso removed.Contains(rec.DeviceId) Then Continue For
            If rec.Circle Is Nothing OrElse rec.Circle.Version <> ExchangeCircleConstants.FormatVersion Then Continue For
            If Not String.Equals(rec.Circle.Id, localState.CircleId, StringComparison.Ordinal) Then Continue For
            If seen.Add(rec.DeviceId) Then result.Add(rec.DeviceId)
        Next
        Return result.AsReadOnly()
    End Function

End Class
#End If
