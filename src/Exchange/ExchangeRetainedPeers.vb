#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json

' DEVICE-EXCHANGE 1.46 section 70 item JG (REMOTE-CONTROL 0.31 rule 35 / case R30).
' Write-once local store of "retained peers": same-account devices without `circle-v1` whose `e2eKey` this device pinned
' before linking into `personal` mode. Stored as plain JSON beside `sealed-trust.json` (public `(deviceId, kem)` pairs only,
' no secrets), scoped to this device's own `deviceId`. Once captured for a scope (even as an empty map), nothing is ever
' added to it; pairs are only removed on revoke, `removedDeviceIds`, key change, or once the peer declares `circle-v1`.
' Pure reads (`HasSnapshot`, `TryGet`) are dormant and create no directory or file.

''' <summary>Storage seam for the write-once retained-peers snapshot of one account entry.</summary>
Friend Interface IExchangeRetainedPeersStore
    ''' <summary>True once a snapshot has been captured for this scope (even when empty). Pure read.</summary>
    Function HasSnapshot(scope As String) As Boolean
    ''' <summary>Returns the stored `kem` for the device in this scope, or "" when absent. Pure read.</summary>
    Function TryGet(scope As String, deviceId As String) As String
    ''' <summary>Captures the initial snapshot for <paramref name="scope"/> if and only if none exists yet.
    ''' Returns True when a snapshot is now held for this scope (newly written or previously captured).</summary>
    Function CaptureOnce(scope As String, peers As IEnumerable(Of KeyValuePair(Of String, String))) As Boolean
    ''' <summary>Removes one peer from the captured snapshot while keeping the snapshot marked as captured.</summary>
    Sub Remove(scope As String, deviceId As String)
    ''' <summary>Clears all retained-peer state for <paramref name="scope"/> and deletes the backing file.</summary>
    Sub ForgetScope(scope As String)
End Interface

''' <summary>In-memory retained-peers store for tests and non-persistent sessions.</summary>
Friend NotInheritable Class ExchangeMemoryRetainedPeersStore
    Implements IExchangeRetainedPeersStore

    Private Const MaxPeers As Integer = 2048

    Private ReadOnly _gate As New Object()
    Private ReadOnly _snapshots As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.Ordinal)

    Public Function HasSnapshot(scope As String) As Boolean Implements IExchangeRetainedPeersStore.HasSnapshot
        If Not ExchangeIds.IsValidId(scope) Then Return False
        SyncLock _gate
            Return _snapshots.ContainsKey(scope)
        End SyncLock
    End Function

    Public Function TryGet(scope As String, deviceId As String) As String Implements IExchangeRetainedPeersStore.TryGet
        If Not ExchangeIds.IsValidId(scope) OrElse String.IsNullOrEmpty(deviceId) Then Return ""
        SyncLock _gate
            Dim map As Dictionary(Of String, String) = Nothing
            Dim kem As String = Nothing
            If _snapshots.TryGetValue(scope, map) AndAlso map.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        End SyncLock
    End Function

    Public Function CaptureOnce(scope As String, peers As IEnumerable(Of KeyValuePair(Of String, String))) As Boolean Implements IExchangeRetainedPeersStore.CaptureOnce
        If Not ExchangeIds.IsValidId(scope) Then Return False
        SyncLock _gate
            If _snapshots.ContainsKey(scope) Then Return True
            Dim map As New Dictionary(Of String, String)(StringComparer.Ordinal)
            If peers IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, String) In peers
                    If map.Count >= MaxPeers Then Exit For
                    If Not ExchangeIds.IsValidId(pair.Key) Then Continue For
                    Dim point As Byte() = Nothing
                    If Not ExchangeDeviceKey.TryParseKem(pair.Value, point) Then Continue For
                    If Not map.ContainsKey(pair.Key) Then map(pair.Key) = pair.Value
                Next
            End If
            _snapshots(scope) = map
            Return True
        End SyncLock
    End Function

    Public Sub Remove(scope As String, deviceId As String) Implements IExchangeRetainedPeersStore.Remove
        If Not ExchangeIds.IsValidId(scope) OrElse String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            Dim map As Dictionary(Of String, String) = Nothing
            If _snapshots.TryGetValue(scope, map) Then map.Remove(deviceId)
        End SyncLock
    End Sub

    Public Sub ForgetScope(scope As String) Implements IExchangeRetainedPeersStore.ForgetScope
        If Not ExchangeIds.IsValidId(scope) Then Return
        SyncLock _gate
            _snapshots.Remove(scope)
        End SyncLock
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeMemoryRetainedPeersStore"
    End Function

End Class

''' <summary>Plain JSON retained-peers store (`retained-peers.json`) beside `sealed-trust.json`.</summary>
Friend NotInheritable Class ExchangeRetainedPeersStore
    Implements IExchangeRetainedPeersStore

    Friend Const FileName As String = "retained-peers.json"
    Private Const FormatVersion As Integer = 1
    Private Const MaxFileBytes As Integer = 1048576
    Private Const MaxPeers As Integer = 2048

    Private ReadOnly _directory As String
    Private ReadOnly _gate As New Object()
    Private _loaded As Boolean
    Private _captured As Boolean
    Private _scope As String = ""
    Private ReadOnly _peers As New Dictionary(Of String, String)(StringComparer.Ordinal)

    Public Sub New(directory As String)
        If String.IsNullOrWhiteSpace(directory) Then Throw New ArgumentException("directory", NameOf(directory))
        _directory = directory
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_directory, FileName)
        End Get
    End Property

    Public Function HasSnapshot(scope As String) As Boolean Implements IExchangeRetainedPeersStore.HasSnapshot
        If Not ExchangeIds.IsValidId(scope) Then Return False
        SyncLock _gate
            EnsureLoaded()
            Return _captured AndAlso String.Equals(_scope, scope, StringComparison.Ordinal)
        End SyncLock
    End Function

    Public Function TryGet(scope As String, deviceId As String) As String Implements IExchangeRetainedPeersStore.TryGet
        If Not ExchangeIds.IsValidId(scope) OrElse String.IsNullOrEmpty(deviceId) Then Return ""
        SyncLock _gate
            EnsureLoaded()
            If Not _captured OrElse Not String.Equals(_scope, scope, StringComparison.Ordinal) Then Return ""
            Dim kem As String = Nothing
            If _peers.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        End SyncLock
    End Function

    Public Function CaptureOnce(scope As String, peers As IEnumerable(Of KeyValuePair(Of String, String))) As Boolean Implements IExchangeRetainedPeersStore.CaptureOnce
        If Not ExchangeIds.IsValidId(scope) Then Return False
        SyncLock _gate
            EnsureLoaded()
            If _captured AndAlso String.Equals(_scope, scope, StringComparison.Ordinal) Then Return True
            Dim previousCaptured As Boolean = _captured
            Dim previousScope As String = _scope
            Dim previousPeers As New Dictionary(Of String, String)(_peers, StringComparer.Ordinal)

            _captured = True
            _scope = scope
            _peers.Clear()
            If peers IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, String) In peers
                    If _peers.Count >= MaxPeers Then Exit For
                    If Not ExchangeIds.IsValidId(pair.Key) Then Continue For
                    Dim point As Byte() = Nothing
                    If Not ExchangeDeviceKey.TryParseKem(pair.Value, point) Then Continue For
                    If Not _peers.ContainsKey(pair.Key) Then _peers(pair.Key) = pair.Value
                Next
            End If
            If Write() Then Return True

            _captured = previousCaptured
            _scope = previousScope
            _peers.Clear()
            For Each pair As KeyValuePair(Of String, String) In previousPeers
                _peers(pair.Key) = pair.Value
            Next
            Return False
        End SyncLock
    End Function

    Public Sub Remove(scope As String, deviceId As String) Implements IExchangeRetainedPeersStore.Remove
        If Not ExchangeIds.IsValidId(scope) OrElse String.IsNullOrEmpty(deviceId) Then Return
        SyncLock _gate
            EnsureLoaded()
            If Not _captured OrElse Not String.Equals(_scope, scope, StringComparison.Ordinal) Then Return
            If Not _peers.ContainsKey(deviceId) Then Return
            Dim previousKem As String = _peers(deviceId)
            _peers.Remove(deviceId)
            If Not Write() Then _peers(deviceId) = previousKem
        End SyncLock
    End Sub

    Public Sub ForgetScope(scope As String) Implements IExchangeRetainedPeersStore.ForgetScope
        If Not ExchangeIds.IsValidId(scope) Then Return
        SyncLock _gate
            EnsureLoaded()
            If Not String.Equals(_scope, scope, StringComparison.Ordinal) Then Return
            _captured = False
            _scope = ""
            _peers.Clear()
            Try
                If File.Exists(FilePath) Then File.Delete(FilePath)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
        End SyncLock
    End Sub

    Private Sub EnsureLoaded()
        If _loaded Then Return
        _loaded = True
        _captured = False
        _scope = ""
        _peers.Clear()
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
                If Not root.TryGetProperty("scope", el) OrElse el.ValueKind <> JsonValueKind.String Then Return
                Dim scope As String = el.GetString()
                If Not ExchangeIds.IsValidId(scope) Then Return
                If Not root.TryGetProperty("peers", el) OrElse el.ValueKind <> JsonValueKind.Object Then Return
                Dim read As New Dictionary(Of String, String)(StringComparer.Ordinal)
                For Each p As JsonProperty In el.EnumerateObject()
                    If read.Count >= MaxPeers Then Exit For
                    If p.Value.ValueKind <> JsonValueKind.String Then Continue For
                    Dim kem As String = p.Value.GetString()
                    Dim point As Byte() = Nothing
                    If ExchangeIds.IsValidId(p.Name) AndAlso ExchangeDeviceKey.TryParseKem(kem, point) Then read(p.Name) = kem
                Next
                _captured = True
                _scope = scope
                For Each pair As KeyValuePair(Of String, String) In read
                    _peers(pair.Key) = pair.Value
                Next
            End Using
        Catch ex As JsonException
            ' A damaged file is treated as not captured so the caller can recapture once.
        End Try
    End Sub

    Private Function Write() As Boolean
        Dim ms As New MemoryStream()
        Using w As New Utf8JsonWriter(ms)
            w.WriteStartObject()
            w.WriteNumber("v", FormatVersion)
            w.WriteString("scope", _scope)
            w.WriteStartObject("peers")
            For Each pair As KeyValuePair(Of String, String) In _peers
                w.WriteString(pair.Key, pair.Value)
            Next
            w.WriteEndObject()
            w.WriteEndObject()
        End Using
        Try
            Directory.CreateDirectory(_directory)
            Sza.AtomicFile.AtomicFile.WriteAllBytes(FilePath, ms.ToArray())
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ExchangeHost.Current.Log("Exchange: the retained peers file could not be written: " & ex.GetType().Name)
            Return False
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeRetainedPeersStore"
    End Function

End Class
#End If
