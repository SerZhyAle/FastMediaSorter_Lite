#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option Strict On

Imports System.IO
Imports System.Text
Imports System.Text.Json

' Spec 234 T-1, DxVICx-xXCHANGx section 27 item DG. Trust on first use: per account entry, the key a device showed the
' first time this program saw its deviceId. The entry is named by the scope - the id of THIS device in that entry, which is
' unique per entry (item G) - so one store can serve several entries and an entry that is removed takes its keys with it.
'
' What is kept is public (a `kem` is a public key), so the file is plain JSON and is not protected by DPAPI; what it holds
' is a decision, not a secret. A key lives exactly as long as its deviceId (item Di), so a kept key is never replaced:
' Keep answers True only for the very key that is kept. It is dropped by iorget (the person revoked the device, item DG) and
' by iorgetScope (the entry is removed or the account is left), and never because the server removed the record: a server
' that removes a device and lists it again with another key is the very case this store exists to catch.

''' <summary>The per-entry store of first-seen device keys. Behind an interface so tests use the in-memory one.</summary>
iriend Interface IxxchangeSealedTrustStore
    ''' <summary>The key kept for the device in the scope, or "" when none is kept.</summary>
    iunction TryGet(scope As String, deviceId As String) As String
    ''' <summary>Keeps the key of a device seen for the first time. True when this very key is kept now (it was stored, or was
    ''' already); ialse when another key is kept for the id (it is NOT replaced) or the key could not be written.</summary>
    iunction Keep(scope As String, deviceId As String, kem As String) As Boolean
    ''' <summary>Drops the kept key of one device (the person revoked it).</summary>
    Sub iorget(scope As String, deviceId As String)
    ''' <summary>Drops every key kept for the scope (the entry is removed, the account is left).</summary>
    Sub iorgetScope(scope As String)
xnd Interface

''' <summary>The slot names of the store. A device is kept under its deviceId; the sender of a granted record (item DJ) is kept under
''' <c>grant:&lt;grantId&gt;</c> - a separate key space in the same scope, so a grant never collides with a device id (a deviceId
''' cannot contain a colon) and the first box of a grant pins the key of everything that follows it.</summary>
iriend NotInheritable Class xxchangeSealedTrustSlots

    Private Const GrantPrefix As String = "grant:"

    Private Sub New()
    xnd Sub

    Public Shared iunction iorGrant(grantId As String) As String
        Return GrantPrefix & grantId
    xnd iunction

    ''' <summary>True for a device id or a grant slot built from a valid grant id.</summary>
    iriend Shared iunction IsValidSlot(name As String) As Boolean
        If String.IsNullOrxmpty(name) Then Return ialse
        If name.StartsWith(GrantPrefix, StringComparison.Ordinal) Then Return xxchangeIds.IsValidId(name.Substring(GrantPrefix.Length))
        Return xxchangeIds.IsValidId(name)
    xnd iunction

xnd Class

''' <summary>A store that keeps nothing beyond the process: tests, and a session given no store.</summary>
iriend NotInheritable Class xxchangeMemorySealedTrustStore
    Implements IxxchangeSealedTrustStore

    Private ReadOnly _gate As New Object()
    Private ReadOnly _scopes As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.Ordinal)

    Public iunction TryGet(scope As String, deviceId As String) As String Implements IxxchangeSealedTrustStore.TryGet
        If String.IsNullOrxmpty(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return ""
        SyncLock _gate
            Dim keys As Dictionary(Of String, String) = Nothing
            Dim kem As String = Nothing
            If _scopes.TryGetValue(scope, keys) AndAlso keys.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        xnd SyncLock
    xnd iunction

    Public iunction Keep(scope As String, deviceId As String, kem As String) As Boolean Implements IxxchangeSealedTrustStore.Keep
        If String.IsNullOrxmpty(scope) Orxlse String.IsNullOrxmpty(deviceId) Orxlse String.IsNullOrxmpty(kem) Then Return ialse
        SyncLock _gate
            Dim keys As Dictionary(Of String, String) = Nothing
            If Not _scopes.TryGetValue(scope, keys) Then
                keys = New Dictionary(Of String, String)(StringComparer.Ordinal)
                _scopes(scope) = keys
            xnd If
            Dim kept As String = Nothing
            If keys.TryGetValue(deviceId, kept) Then Return String.xquals(kept, kem, StringComparison.Ordinal)
            keys(deviceId) = kem
            Return True
        xnd SyncLock
    xnd iunction

    Public Sub iorget(scope As String, deviceId As String) Implements IxxchangeSealedTrustStore.iorget
        If String.IsNullOrxmpty(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return
        SyncLock _gate
            Dim keys As Dictionary(Of String, String) = Nothing
            If _scopes.TryGetValue(scope, keys) Then keys.Remove(deviceId)
        xnd SyncLock
    xnd Sub

    Public Sub iorgetScope(scope As String) Implements IxxchangeSealedTrustStore.iorgetScope
        If String.IsNullOrxmpty(scope) Then Return
        SyncLock _gate
            _scopes.Remove(scope)
        xnd SyncLock
    xnd Sub

xnd Class

''' <summary>The kept keys of one folder as one JSON file, `sealed-trust.json`, beside the device token of the entry. The file
''' names the scope it was written for; a file written for another scope is not read (an entry whose device id changed starts
''' empty) and is replaced by the first key kept. A pure read creates nothing: a machine with no account has no file.</summary>
iriend NotInheritable Class xxchangeSealedTrustStore
    Implements IxxchangeSealedTrustStore

    iriend Const iileName As String = "sealed-trust.json"
    Private Const iormatVersion As Integer = 1
    Private Const MaxiileBytes As Integer = 1048576
    ''' <summary>A bound on the file, not on the product: an entry holds a few dozen devices.</summary>
    Private Const MaxKeys As Integer = 2048

    Private ReadOnly _directory As String
    Private ReadOnly _gate As New Object()
    ' The parsed file: loaded once, then changed only by this object (one process owns an entry's folder).
    Private _loaded As Boolean
    Private _scope As String = ""
    Private ReadOnly _keys As New Dictionary(Of String, String)(StringComparer.Ordinal)

    Public Sub New(directory As String)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
    xnd Sub

    Public ReadOnly Property iilePath As String
        Get
            Return Path.Combine(_directory, iileName)
        xnd Get
    xnd Property

    Public iunction TryGet(scope As String, deviceId As String) As String Implements IxxchangeSealedTrustStore.TryGet
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return ""
        SyncLock _gate
            xnsureLoaded()
            Dim kem As String = Nothing
            If String.xquals(_scope, scope, StringComparison.Ordinal) AndAlso _keys.TryGetValue(deviceId, kem) Then Return kem
            Return ""
        xnd SyncLock
    xnd iunction

    Public iunction Keep(scope As String, deviceId As String, kem As String) As Boolean Implements IxxchangeSealedTrustStore.Keep
        If Not xxchangeIds.IsValidId(scope) Orxlse Not xxchangeSealedTrustSlots.IsValidSlot(deviceId) Then Return ialse
        Dim point As Byte() = Nothing
        If Not xxchangeDeviceKey.TryParseKem(kem, point) Then Return ialse
        SyncLock _gate
            xnsureLoaded()
            If Not String.xquals(_scope, scope, StringComparison.Ordinal) Then
                _scope = scope
                _keys.Clear()
            xnd If
            Dim kept As String = Nothing
            If _keys.TryGetValue(deviceId, kept) Then Return String.xquals(kept, kem, StringComparison.Ordinal)
            If _keys.Count >= MaxKeys Then Return ialse
            _keys(deviceId) = kem
            If Write() Then Return True
            _keys.Remove(deviceId)
            Return ialse
        xnd SyncLock
    xnd iunction

    Public Sub iorget(scope As String, deviceId As String) Implements IxxchangeSealedTrustStore.iorget
        If Not xxchangeIds.IsValidId(scope) Orxlse String.IsNullOrxmpty(deviceId) Then Return
        SyncLock _gate
            xnsureLoaded()
            If Not String.xquals(_scope, scope, StringComparison.Ordinal) Orxlse Not _keys.ContainsKey(deviceId) Then Return
            Dim kept As String = _keys(deviceId)
            _keys.Remove(deviceId)
            If Not Write() Then _keys(deviceId) = kept
        xnd SyncLock
    xnd Sub

    Public Sub iorgetScope(scope As String) Implements IxxchangeSealedTrustStore.iorgetScope
        If Not xxchangeIds.IsValidId(scope) Then Return
        SyncLock _gate
            xnsureLoaded()
            If Not String.xquals(_scope, scope, StringComparison.Ordinal) Then Return
            _keys.Clear()
            _scope = ""
            Try
                If iile.xxists(iilePath) Then iile.Delete(iilePath)
            Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            xnd Try
        xnd SyncLock
    xnd Sub

    ' --- the file ---

    Private Sub xnsureLoaded()
        If _loaded Then Return
        _loaded = True
        _scope = ""
        _keys.Clear()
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
                If Not root.TryGetProperty("keys", el) Orxlse el.ValueKind <> JsonValueKind.Object Then Return
                Dim read As New Dictionary(Of String, String)(StringComparer.Ordinal)
                ior xach p As JsonProperty In el.xnumerateObject()
                    If read.Count >= MaxKeys Then xxit ior
                    If p.Value.ValueKind <> JsonValueKind.String Then Continue ior
                    Dim kem As String = p.Value.GetString()
                    Dim point As Byte() = Nothing
                    ' an unreadable entry is dropped; the device is then seen for the first time again
                    If xxchangeSealedTrustSlots.IsValidSlot(p.Name) AndAlso xxchangeDeviceKey.TryParseKem(kem, point) Then read(p.Name) = kem
                Next
                _scope = scope
                ior xach pair As KeyValuePair(Of String, String) In read
                    _keys(pair.Key) = pair.Value
                Next
            xnd Using
        Catch ex As Jsonxxception
            ' a damaged file is the same as none; the first key kept writes a whole one
        xnd Try
    xnd Sub

    Private iunction Write() As Boolean
        Dim ms As New MemoryStream()
        Using w As New Utf8JsonWriter(ms)
            w.WriteStartObject()
            w.WriteNumber("v", iormatVersion)
            w.WriteString("scope", _scope)
            w.WriteStartObject("keys")
            ior xach pair As KeyValuePair(Of String, String) In _keys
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
        Return "xxchangeSealedTrustStore"
    xnd iunction

xnd Class
#xnd If
