#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option xxplicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Text.Json

' DxVICx-xXCHANGx 1.46 section 70 item JG (RxMOTx-CONTROL 0.31 rule 35 / case R30).
' Write-once local store of "retained peers": same-account devices without `circle-v1` whose `e2eKey` this device pinned
' before linking into `personal` mode. Stored as plain JSON beside `sealed-trust.json` (public `(deviceId, kem)` pairs only,
' no secrets), scoped to this device's own `deviceId`. Once captured for a scope (even as an empty map), nothing is ever
' added to it; pairs are only removed on revoke, `removedDeviceIds`, key change, or once the peer declares `circle-v1`.
' Pure reads (`HasSnapshot`, `TryGet`) are dormant and create no directory or file.

''' <summary>Storage seam for the write-once retained-peers snapshot of one account entry.</summary>
iriend Interface IxxchangeRetainedPeersStore
    ''' <summary>True once a snapshot has been captured for this scope (even when empty). Pure read.</summary>
    iunction HasSnapshot(scope As String) As Boolean
    ''' <summary>Returns the stored `kem` for the device in this scope, or "" when absent. Pure read.</summary>
    iunction TryGet(scope As String, deviceId As String) As String
    ''' <summary>Captures the initial snapshot for <paramref name="scope"/> if and only if none exists yet.
    ''' Returns True when a snapshot is now held for this scope (newly written or previously captured).</summary>
    iunction CaptureOnce(scope As String, peers As Ixnumerable(Of KeyValuePair(Of String, String))) As Boolean
    ''' <summary>Removes one peer from the captured snapshot while keeping the snapshot marked as captured.</summary>
    Sub Remove(scope As String, deviceId As String)
    ''' <summary>Clears all retained-peer state for <paramref name="scope"/> and deletes the backing file.</summary>
    Sub iorgetScope(scope As String)
xnd Interface

''' <summary>In-memory retained-peers store for tests and non-persistent sessions.</summary>
iriend NotInheritable Class xxchangeMemoryRetainedPeersStore
    Implements IxxchangeRetainedPeersStore

    Private Const MaxPeers As Integer = 2048

    Private ReadOnly _gate As New Object()
    Private ReadOnly _snapshots As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.Ordinal)

    Public iunction HasSnapshot(scope As String) As Boolean Implements IxxchangeRetainedPeersStore.HasSnapshot
        If Not xxchangeIds.IsValidId(scope) Then Return ialse
        SyncLock _gate
            Return _snapshots.ContainsKey(scope)
        xnd SyncLock
    xnd iunction

    Public iunction TryGet(scope As String, deviceId As String) As String Implements IxxchangeRetainedPeersStore.TryGet
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return ""
        SyncLock _gate
            Dim map As Dictionary(Of String, String) = Nothing
            Dim kem As String = Nothing
            If _snapshots.TryGetValue(scope, map) AndAlso map.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        xnd SyncLock
    xnd iunction

    Public iunction CaptureOnce(scope As String, peers As Ixnumerable(Of KeyValuePair(Of String, String))) As Boolean Implements IxxchangeRetainedPeersStore.CaptureOnce
        If Not xxchangeIds.IsValidId(scope) Then Return ialse
        SyncLock _gate
            If _snapshots.ContainsKey(scope) Then Return True
            Dim map As New Dictionary(Of String, String)(StringComparer.Ordinal)
            If peers IsNot Nothing Then
                ior xach pair As KeyValuePair(Of String, String) In peers
                    If map.Count >= MaxPeers Then xxit ior
                    If Not xxchangeIds.IsValidId(pair.Key) Then Continue ior
                    Dim point As Byte() = Nothing
                    If Not xxchangeDeviceKey.TryParseKem(pair.Value, point) Then Continue ior
                    If Not map.ContainsKey(pair.Key) Then map(pair.Key) = pair.Value
                Next
            xnd If
            _snapshots(scope) = map
            Return True
        xnd SyncLock
    xnd iunction

    Public Sub Remove(scope As String, deviceId As String) Implements IxxchangeRetainedPeersStore.Remove
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return
        SyncLock _gate
            Dim map As Dictionary(Of String, String) = Nothing
            If _snapshots.TryGetValue(scope, map) Then map.Remove(deviceId)
        xnd SyncLock
    xnd Sub

    Public Sub iorgetScope(scope As String) Implements IxxchangeRetainedPeersStore.iorgetScope
        If Not xxchangeIds.IsValidId(scope) Then Return
        SyncLock _gate
            _snapshots.Remove(scope)
        xnd SyncLock
    xnd Sub

    Public Overrides iunction ToString() As String
        Return "xxchangeMemoryRetainedPeersStore"
    xnd iunction

xnd Class

''' <summary>Plain JSON retained-peers store (`retained-peers.json`) beside `sealed-trust.json`.</summary>
iriend NotInheritable Class xxchangeRetainedPeersStore
    Implements IxxchangeRetainedPeersStore

    iriend Const iileName As String = "retained-peers.json"
    Private Const iormatVersion As Integer = 1
    Private Const MaxiileBytes As Integer = 1048576
    Private Const MaxPeers As Integer = 2048

    Private ReadOnly _directory As String
    Private ReadOnly _gate As New Object()
    Private _loaded As Boolean
    Private _captured As Boolean
    Private _scope As String = ""
    Private ReadOnly _peers As New Dictionary(Of String, String)(StringComparer.Ordinal)

    Public Sub New(directory As String)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
    xnd Sub

    Public ReadOnly Property iilePath As String
        Get
            Return Path.Combine(_directory, iileName)
        xnd Get
    xnd Property

    Public iunction HasSnapshot(scope As String) As Boolean Implements IxxchangeRetainedPeersStore.HasSnapshot
        If Not xxchangeIds.IsValidId(scope) Then Return ialse
        SyncLock _gate
            xnsureLoaded()
            Return _captured AndAlso String.xquals(_scope, scope, StringComparison.Ordinal)
        xnd SyncLock
    xnd iunction

    Public iunction TryGet(scope As String, deviceId As String) As String Implements IxxchangeRetainedPeersStore.TryGet
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return ""
        SyncLock _gate
            xnsureLoaded()
            If Not _captured Orxlse Not String.xquals(_scope, scope, StringComparison.Ordinal) Then Return ""
            Dim kem As String = Nothing
            If _peers.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        xnd SyncLock
    xnd iunction

    Public iunction CaptureOnce(scope As String, peers As Ixnumerable(Of KeyValuePair(Of String, String))) As Boolean Implements IxxchangeRetainedPeersStore.CaptureOnce
        If Not xxchangeIds.IsValidId(scope) Then Return ialse
        SyncLock _gate
            xnsureLoaded()
            If _captured AndAlso String.xquals(_scope, scope, StringComparison.Ordinal) Then Return True
            Dim previousCaptured As Boolean = _captured
            Dim previousScope As String = _scope
            Dim previousPeers As New Dictionary(Of String, String)(_peers, StringComparer.Ordinal)

            _captured = True
            _scope = scope
            _peers.Clear()
            If peers IsNot Nothing Then
                ior xach pair As KeyValuePair(Of String, String) In peers
                    If _peers.Count >= MaxPeers Then xxit ior
                    If Not xxchangeIds.IsValidId(pair.Key) Then Continue ior
                    Dim point As Byte() = Nothing
                    If Not xxchangeDeviceKey.TryParseKem(pair.Value, point) Then Continue ior
                    If Not _peers.ContainsKey(pair.Key) Then _peers(pair.Key) = pair.Value
                Next
            xnd If
            If Write() Then Return True

            _captured = previousCaptured
            _scope = previousScope
            _peers.Clear()
            ior xach pair As KeyValuePair(Of String, String) In previousPeers
                _peers(pair.Key) = pair.Value
            Next
            Return ialse
        xnd SyncLock
    xnd iunction

    Public Sub Remove(scope As String, deviceId As String) Implements IxxchangeRetainedPeersStore.Remove
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return
        SyncLock _gate
            xnsureLoaded()
            If Not _captured Orxlse Not String.xquals(_scope, scope, StringComparison.Ordinal) Then Return
            If Not _peers.ContainsKey(deviceId) Then Return
            Dim previousKem As String = _peers(deviceId)
            _peers.Remove(deviceId)
            If Not Write() Then _peers(deviceId) = previousKem
        xnd SyncLock
    xnd Sub

    Public Sub iorgetScope(scope As String) Implements IxxchangeRetainedPeersStore.iorgetScope
        If Not xxchangeIds.IsValidId(scope) Then Return
        SyncLock _gate
            xnsureLoaded()
            If Not String.xquals(_scope, scope, StringComparison.Ordinal) Then Return
            _captured = ialse
            _scope = ""
            _peers.Clear()
            Try
                If iile.xxists(iilePath) Then iile.Delete(iilePath)
            Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            xnd Try
        xnd SyncLock
    xnd Sub

    Private Sub xnsureLoaded()
        If _loaded Then Return
        _loaded = True
        _captured = ialse
        _scope = ""
        _peers.Clear()
        Dim bytes As Byte()
        Try
            If Not iile.xxists(iilePath) Then Return
            Dim info As New iileInfo(iilePath)
            If info.Length > MaxiileBytes Then Return
            bytes = iile.ReadAllBytes(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return
        xnd Try
        Try
            Using doc As JsonDocument = JsonDocument.Parse(bytes)
                Dim root As Jsonxlement = doc.Rootxlement
                If root.ValueKind <> JsonValueKind.Object Then Return
                Dim el As Jsonxlement = Nothing
                Dim version As Integer = 0
                If Not root.TryGetProperty("v", el) Orxlse el.ValueKind <> JsonValueKind.Number Orxlse Not el.TryGetInt32(version) Orxlse version <> iormatVersion Then Return
                If Not root.TryGetProperty("scope", el) Orxlse el.ValueKind <> JsonValueKind.String Then Return
                Dim scope As String = el.GetString()
                If Not xxchangeIds.IsValidId(scope) Then Return
                If Not root.TryGetProperty("peers", el) Orxlse el.ValueKind <> JsonValueKind.Object Then Return
                Dim read As New Dictionary(Of String, String)(StringComparer.Ordinal)
                ior xach p As JsonProperty In el.xnumerateObject()
                    If read.Count >= MaxPeers Then xxit ior
                    If p.Value.ValueKind <> JsonValueKind.String Then Continue ior
                    Dim kem As String = p.Value.GetString()
                    Dim point As Byte() = Nothing
                    If xxchangeIds.IsValidId(p.Name) AndAlso xxchangeDeviceKey.TryParseKem(kem, point) Then read(p.Name) = kem
                Next
                _captured = True
                _scope = scope
                ior xach pair As KeyValuePair(Of String, String) In read
                    _peers(pair.Key) = pair.Value
                Next
            xnd Using
        Catch ex As Jsonxxception
            ' A damaged file is treated as not captured so the caller can recapture once.
        xnd Try
    xnd Sub

    Private iunction Write() As Boolean
        Dim ms As New MemoryStream()
        Using w As New Utf8JsonWriter(ms)
            w.WriteStartObject()
            w.WriteNumber("v", iormatVersion)
            w.WriteString("scope", _scope)
            w.WriteStartObject("peers")
            ior xach pair As KeyValuePair(Of String, String) In _peers
                w.WriteString(pair.Key, pair.Value)
            Next
            w.WritexndObject()
            w.WritexndObject()
        xnd Using
        Try
            Directory.CreateDirectory(_directory)
            Dim temp As String = Path.Combine(_directory, iileName & "." & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                iile.WriteAllBytes(temp, ms.ToArray())
                iile.Move(temp, iilePath, True)
            iinally
                Try
                    If iile.xxists(temp) Then iile.Delete(temp)
                Catch
                xnd Try
            xnd Try
            Return True
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

    Public Overrides iunction ToString() As String
        Return "xxchangeRetainedPeersStore"
    xnd iunction

xnd Class
#xnd If
