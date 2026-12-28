#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Net.Http
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading

' FMSWIN-0962: the public surface of the Drive channel for a host that has only the package (DEVICE-EXCHANGE sections 8 and
' 24, amendment 54, consumed as written): this device's record, the account's device records, FILES packets both ways and the
' manifest reader. It wraps the Friend Drive types; no token, no HTTP type and no internal Drive type crosses it - every public
' value here is a copy.

''' <summary>Where the Drive channel keeps its files: the signed-in Drive of an <see cref="ExchangeKitClient"/>
''' (<see cref="ExchangeKitClient.GetDriveStore"/>) or an in-memory Drive for a host's own self-test (<see cref="CreateInMemory"/>).</summary>
Public NotInheritable Class ExchangeKitDriveStore

    Private Shared ReadOnly NoDelay As Func(Of TimeSpan, CancellationToken, Task) = Function(span As TimeSpan, token As CancellationToken) Task.CompletedTask

    Private ReadOnly _newClient As Func(Of ExchangeDriveClient)
    Private ReadOnly _memory As ExchangeKitMemoryDriveHandler
    Private _advancedMs As Long

    Private Sub New(newClient As Func(Of ExchangeDriveClient), memory As ExchangeKitMemoryDriveHandler)
        _newClient = newClient
        _memory = memory
    End Sub

    Friend Shared Function OverDrive(http As HttpClient, tokens As IExchangeDriveTokens) As ExchangeKitDriveStore
        Return New ExchangeKitDriveStore(Function() New ExchangeDriveClient(http, tokens), Nothing)
    End Function

    ''' <summary>An empty in-memory Drive. Every channel made over the same store sees the same files, so two channels with two
    ''' device ids act as two devices of one account. Its clock starts at the machine's UTC time and moves only by
    ''' <see cref="AdvanceClock"/>.</summary>
    Public Shared Function CreateInMemory() As ExchangeKitDriveStore
        Dim memory As New ExchangeKitMemoryDriveHandler(DateTimeOffset.UtcNow)
        Dim http As New HttpClient(memory, False)
        Dim tokens As New ExchangeKitMemoryDriveTokens()
        Return New ExchangeKitDriveStore(Function() New ExchangeDriveClient(http, tokens, NoDelay, Function() 0.5), memory)
    End Function

    Public ReadOnly Property IsInMemory As Boolean
        Get
            Return _memory IsNot Nothing
        End Get
    End Property

    ''' <summary>In-memory only: moves Drive's clock (expiry is judged on it) and the record refresh schedule of every
    ''' channel over this store, so <see cref="ExchangeKitDriveChannel.RefreshAsync"/> sees the time as passed.</summary>
    Public Sub AdvanceClock(span As TimeSpan)
        RequireMemory().Advance(span)
        Interlocked.Add(_advancedMs, CLng(span.TotalMilliseconds))
    End Sub

    ''' <summary>The clock a channel's refresh schedule runs on: Nothing (the directory's own) over a real Drive.</summary>
    Friend Function ScheduleClock() As Func(Of Long)
        If _memory Is Nothing Then Return Nothing
        Return Function() CLng(Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / Diagnostics.Stopwatch.Frequency) + Interlocked.Read(_advancedMs)
    End Function

    ''' <summary>In-memory only: the quota the store reports (0 = unlimited); usage is the stored bytes plus <paramref name="otherUsageBytes"/>.</summary>
    Public Sub SetQuota(limitBytes As Long, Optional otherUsageBytes As Long = 0)
        Dim memory As ExchangeKitMemoryDriveHandler = RequireMemory()
        memory.QuotaLimit = Math.Max(0L, limitBytes)
        memory.QuotaUsage = Math.Max(0L, otherUsageBytes)
    End Sub

    ''' <summary>In-memory only: how many files and folders the store holds.</summary>
    Public ReadOnly Property FileCount As Integer
        Get
            Return RequireMemory().FileCount
        End Get
    End Property

    Private Function RequireMemory() As ExchangeKitMemoryDriveHandler
        If _memory Is Nothing Then Throw New InvalidOperationException("only the in-memory store offers this")
        Return _memory
    End Function

    Friend Function NewClient() As ExchangeDriveClient
        Return _newClient()
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeKitDriveStore)
    End Function
End Class

''' <summary>Why a Drive call failed.</summary>
Public Enum ExchangeKitDriveFailure
    None = ExchangeDriveFailure.None
    ''' <summary>No sign-in, or Google no longer honours it: sign in again.</summary>
    SignedOut = ExchangeDriveFailure.SignedOut
    Unavailable = ExchangeDriveFailure.Unavailable
    DailyLimit = ExchangeDriveFailure.DailyLimit
    DriveFull = ExchangeDriveFailure.DriveFull
    NotFound = ExchangeDriveFailure.NotFound
    Offline = ExchangeDriveFailure.Offline
    Other = ExchangeDriveFailure.Other
    ClientRejected = ExchangeDriveFailure.ClientRejected
End Enum

''' <summary>A failed Drive call. Carries the kind and the HTTP status only.</summary>
Public NotInheritable Class ExchangeKitDriveException
    Inherits IOException

    Public ReadOnly Property Failure As ExchangeKitDriveFailure
    Public ReadOnly Property StatusCode As Integer

    Friend Sub New(inner As ExchangeDriveException)
        MyBase.New(inner.Message)
        Failure = CType(inner.Failure, ExchangeKitDriveFailure)
        StatusCode = inner.StatusCode
    End Sub
End Class

''' <summary>This device's `fmsx-device` record as the host describes it (DEVICE-EXCHANGE 8.1).</summary>
Public NotInheritable Class ExchangeKitDriveDeviceRecord
    Public Property DeviceName As String = ""
    ''' <summary>The host's product name on the wire.</summary>
    Public Property Product As String = ""
    Public Property ProductVersion As String = ""
    Public Property Platform As String = ""
    Public Property Roles As IReadOnlyList(Of String) = Array.Empty(Of String)()
    ''' <summary>Optional: the device's public `e2eKey` value (kem).</summary>
    Public Property E2eKem As String = ""
    Public Property Capabilities As IReadOnlyList(Of String) = Array.Empty(Of String)()
End Class

''' <summary>One device of the account as its Drive record says, presence judged on Drive's clock.</summary>
Public NotInheritable Class ExchangeKitDriveDevice
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property Product As String
    Public ReadOnly Property ProductVersion As String
    Public ReadOnly Property Platform As String
    ''' <summary>`online` while the record is within its ttl on Drive's clock, else `offline`.</summary>
    Public ReadOnly Property Presence As String
    Public ReadOnly Property LastSeen As String
    Public ReadOnly Property Roles As IReadOnlyList(Of String)
    Public ReadOnly Property Capabilities As IReadOnlyList(Of String)

    Public ReadOnly Property IsOnline As Boolean
        Get
            Return String.Equals(Presence, ExchangeWire.PresenceOnline, StringComparison.Ordinal)
        End Get
    End Property

    Friend Sub New(record As ExchangeDeviceRecord)
        DeviceId = If(record.DeviceId, "")
        Name = If(record.DeviceName, "")
        Product = If(record.Product, "")
        ProductVersion = If(record.ProductVersion, "")
        Platform = If(record.Platform, "")
        Presence = If(record.Presence, "")
        LastSeen = If(record.LastSeen, "")
        Roles = If(record.Roles, Array.Empty(Of String)()).ToArray()
        Capabilities = If(record.Capabilities, Array.Empty(Of String)()).ToArray()
    End Sub
End Class

''' <summary>One read of the account's device records.</summary>
Public NotInheritable Class ExchangeKitDriveDevices
    ''' <summary>The other devices (this device's own record is left out).</summary>
    Public ReadOnly Property Devices As IReadOnlyList(Of ExchangeKitDriveDevice)
    ''' <summary>Record files that were refused (unknown version, broken body): skipped, not errors.</summary>
    Public ReadOnly Property SkippedFiles As Integer

    Friend Sub New(devices As IReadOnlyList(Of ExchangeKitDriveDevice), skippedFiles As Integer)
        Me.Devices = devices
        Me.SkippedFiles = skippedFiles
    End Sub
End Class

''' <summary>Bytes moved so far of a send or a receive.</summary>
Public Structure ExchangeKitDriveProgress
    Public ReadOnly Property DoneBytes As Long
    Public ReadOnly Property TotalBytes As Long

    Public Sub New(doneBytes As Long, totalBytes As Long)
        Me.DoneBytes = doneBytes
        Me.TotalBytes = totalBytes
    End Sub
End Structure

Public Enum ExchangeKitDriveSendOutcome
    ''' <summary>The manifest landed: the packet waits in the queue.</summary>
    Sent
    ''' <summary>A file name outside the contract's forms, a repeated name, too many files or no file.</summary>
    BadPacket
    TooLarge
    ''' <summary>The packet would not fit on Drive; see <see cref="ExchangeKitDriveSendResult.FreeBytes"/>.</summary>
    DriveFull
    ''' <summary>A local file is missing or could not be read.</summary>
    FileUnreadable
    Cancelled
    ''' <summary>A Drive call failed; see <see cref="ExchangeKitDriveSendResult.Failure"/>.</summary>
    DriveFailed
End Enum

Public NotInheritable Class ExchangeKitDriveSendResult
    Public ReadOnly Property Outcome As ExchangeKitDriveSendOutcome
    Public ReadOnly Property PacketId As String
    Public ReadOnly Property FreeBytes As Long
    Public ReadOnly Property Failure As ExchangeKitDriveFailure

    Friend Sub New(outcome As ExchangeKitDriveSendOutcome, packetId As String, freeBytes As Long, failure As ExchangeKitDriveFailure)
        Me.Outcome = outcome
        Me.PacketId = If(packetId, "")
        Me.FreeBytes = freeBytes
        Me.Failure = failure
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeKitDriveSendOutcome.Sent
        End Get
    End Property
End Class

''' <summary>One file of a waiting packet as its manifest declares it.</summary>
Public NotInheritable Class ExchangeKitDrivePacketFile
    Public ReadOnly Property Name As String
    Public ReadOnly Property Size As Long
    Public ReadOnly Property Sha256 As String

    Friend Sub New(name As String, size As Long, sha256 As String)
        Me.Name = If(name, "")
        Me.Size = size
        Me.Sha256 = If(sha256, "")
    End Sub
End Class

''' <summary>A FILES (or MEDIA_FILES) packet this device may take.</summary>
Public NotInheritable Class ExchangeKitDrivePacket
    Public ReadOnly Property PacketId As String
    Public ReadOnly Property SenderDeviceId As String
    Public ReadOnly Property SenderDeviceName As String
    ''' <summary>True when the packet names this device; False for a packet offered to every device of the account.</summary>
    Public ReadOnly Property IsTargeted As Boolean
    Public ReadOnly Property CreatedAt As DateTimeOffset?
    Public ReadOnly Property TotalBytes As Long
    Public ReadOnly Property Files As IReadOnlyList(Of ExchangeKitDrivePacketFile)

    Friend Sub New(packet As ExchangeDrivePacket)
        Dim m As ExchangeDrivePacketManifest = packet.Manifest
        PacketId = packet.PacketId
        SenderDeviceId = If(m.SenderDeviceId, "")
        SenderDeviceName = If(m.SenderDeviceName, "")
        IsTargeted = packet.Address = ExchangeDriveAddress.ThisDevice
        If packet.HasManifestCreatedAt Then CreatedAt = packet.ManifestCreatedAt
        Dim items As IReadOnlyList(Of ExchangeDrivePacketItem) = ExchangeDrivePackets.ExpectedItems(m)
        Files = items.Select(Function(i) New ExchangeKitDrivePacketFile(i.Name, i.Size, i.Sha256)).ToArray()
        TotalBytes = items.Sum(Function(i) Math.Max(0L, i.Size))
    End Sub
End Class

Public Enum ExchangeKitDriveReceiveOutcome
    ''' <summary>Every file arrived whole and was saved.</summary>
    Received
    ''' <summary>The packet is no longer in the queue (taken, deleted or expired), or was never listed by <see cref="ExchangeKitDriveChannel.PollAsync"/>.</summary>
    NotFound
    NotForThisDevice
    ''' <summary>The manifest names a file the packet does not hold.</summary>
    MissingFile
    ''' <summary>A file is not the size or SHA-256 the manifest says: nothing was placed.</summary>
    Corrupt
    Cancelled
    DriveFailed
End Enum

Public NotInheritable Class ExchangeKitDriveReceiveResult
    Public ReadOnly Property Outcome As ExchangeKitDriveReceiveOutcome
    ''' <summary>The saved files, in manifest order (a name already taken got a " (2)" style suffix).</summary>
    Public ReadOnly Property SavedPaths As IReadOnlyList(Of String)
    Public ReadOnly Property FailedName As String
    ''' <summary>True when the packet was deleted from Drive (a targeted packet taken in full).</summary>
    Public ReadOnly Property PacketDeleted As Boolean
    Public ReadOnly Property Failure As ExchangeKitDriveFailure

    Friend Sub New(outcome As ExchangeKitDriveReceiveOutcome, savedPaths As IReadOnlyList(Of String), failedName As String, packetDeleted As Boolean,
                   failure As ExchangeKitDriveFailure)
        Me.Outcome = outcome
        Me.SavedPaths = If(savedPaths, Array.Empty(Of String)())
        Me.FailedName = If(failedName, "")
        Me.PacketDeleted = packetDeleted
        Me.Failure = failure
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = ExchangeKitDriveReceiveOutcome.Received
        End Get
    End Property
End Class

''' <summary>Why a manifest was skipped (<see cref="ExchangeKitDriveManifest.IsRead"/> False).</summary>
Public Enum ExchangeKitDriveManifestSkip
    None
    ''' <summary>Not a JSON object, over the size bound, a member of the wrong type, or files that disagree with fileNames.</summary>
    Malformed
    ''' <summary>A packetId or a file name outside the contract's forms.</summary>
    BadName
    ''' <summary>A payloadKind this reader does not know.</summary>
    UnknownKind
    ''' <summary>A kind that exists only from schemaVersion 2, written without it.</summary>
    KindNeedsSchemaVersion2
End Enum

''' <summary>A manifest.json as the kit's reader decodes it: the read/skip verdict and the decoded members.</summary>
Public NotInheritable Class ExchangeKitDriveManifest
    Public ReadOnly Property IsRead As Boolean
    Public ReadOnly Property Skip As ExchangeKitDriveManifestSkip
    Public ReadOnly Property PacketId As String = ""
    Public ReadOnly Property SchemaVersion As Integer
    ''' <summary>The `payloadKind` as written (FILES, MEDIA_FILES, SETTINGS, CLIPBOARD, REQUEST, REPLY, COMMAND_REQUEST, COMMAND_RESULT..).</summary>
    Public ReadOnly Property PayloadKind As String = ""
    Public ReadOnly Property CreatedAtEpochMs As Long
    Public ReadOnly Property SenderDeviceId As String = ""
    Public ReadOnly Property SenderDeviceName As String = ""
    ''' <summary>"" when absent or null.</summary>
    Public ReadOnly Property TargetDeviceId As String = ""
    ''' <summary>"" when absent or null.</summary>
    Public ReadOnly Property TargetDeviceName As String = ""
    ''' <summary>PENDING, CLAIMED or EXPIRED (absent reads as PENDING).</summary>
    Public ReadOnly Property Status As String = ""
    Public ReadOnly Property TotalSizeBytes As Long
    ''' <summary>As written; 0 when absent.</summary>
    Public ReadOnly Property TtlDays As Integer
    Public ReadOnly Property TtlSeconds As Integer
    ''' <summary>The lifetime the reader applies in seconds (ttlSeconds, else ttlDays, else the kind's default); -1 = never expires.</summary>
    Public ReadOnly Property LifetimeSeconds As Long
    Public ReadOnly Property FileNames As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public ReadOnly Property Files As IReadOnlyList(Of ExchangeKitDrivePacketFile) = Array.Empty(Of ExchangeKitDrivePacketFile)()
    Public ReadOnly Property InReplyTo As String = ""
    Public ReadOnly Property ClipKind As String = ""
    Public ReadOnly Property Outcome As String = ""
    Public ReadOnly Property Reason As String = ""
    Public ReadOnly Property AsOf As String = ""
    Public ReadOnly Property Final As Boolean
    ''' <summary>The `request` member as raw JSON; "" when absent.</summary>
    Public ReadOnly Property RequestJson As String = ""

    Private Sub New(skip As ExchangeKitDriveManifestSkip)
        Me.Skip = skip
    End Sub

    Private Sub New(m As ExchangeDrivePacketManifest, skip As ExchangeKitDriveManifestSkip)
        Me.Skip = skip
        IsRead = skip = ExchangeKitDriveManifestSkip.None
        PacketId = m.PacketId
        SchemaVersion = m.SchemaVersion
        PayloadKind = m.PayloadKindText
        CreatedAtEpochMs = m.CreatedAtEpochMs
        SenderDeviceId = m.SenderDeviceId
        SenderDeviceName = m.SenderDeviceName
        TargetDeviceId = m.TargetDeviceId
        TargetDeviceName = m.TargetDeviceName
        Select Case m.Status
            Case ExchangeDrivePacketStatus.Claimed : Status = "CLAIMED"
            Case ExchangeDrivePacketStatus.Expired : Status = "EXPIRED"
            Case Else : Status = "PENDING"
        End Select
        TotalSizeBytes = m.TotalSizeBytes
        TtlDays = m.TtlDays
        TtlSeconds = m.TtlSeconds
        If m.PayloadKind <> ExchangeDrivePayloadKind.Unknown Then LifetimeSeconds = ExchangeDrivePackets.LifetimeSeconds(m)
        FileNames = If(m.FileNames, Array.Empty(Of String)()).ToArray()
        Files = If(m.Files, Array.Empty(Of ExchangeDrivePacketItem)()).Select(Function(i) New ExchangeKitDrivePacketFile(i.Name, i.Size, i.Sha256)).ToArray()
        InReplyTo = m.InReplyTo
        ClipKind = m.ClipKind
        Outcome = m.Outcome
        Reason = m.Reason
        AsOf = m.AsOf
        Final = m.Final
        RequestJson = m.RequestJson
    End Sub

    ''' <summary>Reads a manifest.json body. Never throws on content: a manifest the contract says to skip comes back with
    ''' <see cref="IsRead"/> False and the reason in <see cref="Skip"/>.</summary>
    Public Shared Function Decode(body As Byte()) As ExchangeKitDriveManifest
        Dim manifest As ExchangeDrivePacketManifest = Nothing
        Dim refusal As ExchangeDriveManifestRefusal = ExchangeDriveManifestRefusal.None
        If Not ExchangeDrivePackets.TryDecode(body, manifest, refusal) Then
            Return New ExchangeKitDriveManifest(If(refusal = ExchangeDriveManifestRefusal.BadName, ExchangeKitDriveManifestSkip.BadName, ExchangeKitDriveManifestSkip.Malformed))
        End If
        Dim skip As ExchangeKitDriveManifestSkip = ExchangeKitDriveManifestSkip.None
        If manifest.PayloadKind = ExchangeDrivePayloadKind.Unknown Then
            skip = ExchangeKitDriveManifestSkip.UnknownKind
        ElseIf ExchangeDrivePackets.LacksRequiredSchemaVersion(manifest) Then
            skip = ExchangeKitDriveManifestSkip.KindNeedsSchemaVersion2
        End If
        Return New ExchangeKitDriveManifest(manifest, skip)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeKitDriveManifest)
    End Function
End Class

''' <summary>
''' The Drive channel of one device over one store: this device's record (publish, refresh every ttl/3, stale own records swept
''' on start), the account's device records, and FILES packets both ways. One instance per device id; calls are serialised.
''' </summary>
Public NotInheritable Class ExchangeKitDriveChannel

    Private ReadOnly _client As ExchangeDriveClient
    Private ReadOnly _directory As ExchangeDriveDirectory
    Private ReadOnly _queue As ExchangeDriveQueue
    Private ReadOnly _ownDeviceId As String
    Private ReadOnly _gate As New SemaphoreSlim(1, 1)
    Private ReadOnly _listed As New Dictionary(Of String, ExchangeDrivePacket)(StringComparer.Ordinal)

    ''' <param name="ownDeviceId">This device's exchange device id (the id form of the contract).</param>
    ''' <param name="handledFile">Optional file that remembers the untargeted packets this device already took; without it the
    ''' memory lasts as long as this instance.</param>
    Public Sub New(store As ExchangeKitDriveStore, ownDeviceId As String, ownDeviceName As String, Optional handledFile As String = Nothing)
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        If Not ExchangeIds.IsValidId(ownDeviceId) Then Throw New ArgumentException("the device id is not in the id form", NameOf(ownDeviceId))
        _ownDeviceId = ownDeviceId
        _client = store.NewClient()
        _directory = New ExchangeDriveDirectory(_client, ownDeviceId, monotonicMs:=store.ScheduleClock())
        Dim handled As IExchangeDriveHandledStore = If(String.IsNullOrEmpty(handledFile),
                                                       CType(New ExchangeDriveMemoryHandledStore(), IExchangeDriveHandledStore),
                                                       New ExchangeDriveFileHandledStore(handledFile))
        _queue = New ExchangeDriveQueue(_client, ownDeviceId, ownDeviceName, handled)
    End Sub

    ''' <summary>The device record's ttl (seconds) and how often <see cref="RefreshAsync"/> should be called: a third of it.</summary>
    Public Shared ReadOnly Property DeviceTtlSeconds As Integer = ExchangeDriveRecords.DeviceTtlSeconds
    Public Shared ReadOnly Property RefreshIntervalSeconds As Integer = ExchangeDriveRecords.RewriteIntervalSeconds(ExchangeDriveRecords.DeviceTtlSeconds)
    ''' <summary>Above this size a file is uploaded resumably from its stream.</summary>
    Public Shared ReadOnly Property ResumableThresholdBytes As Long = ExchangeDrivePackets.ResumableThresholdBytes

    ' ------------------------------------------------------------------------------------------ records

    ''' <summary>On start: deletes this device's own records that are past their ttl on Drive's clock. Returns how many.</summary>
    Public Function CleanUpOnStartAsync(Optional ct As CancellationToken = Nothing) As Task(Of Integer)
        Return GuardAsync(Function() _directory.DeleteOwnExpiredAsync(ct), ct)
    End Function

    ''' <summary>Writes (or rewrites) this device's `fmsx-device` record and keeps it standing for <see cref="RefreshAsync"/>.</summary>
    Public Function PublishOwnDeviceAsync(record As ExchangeKitDriveDeviceRecord, Optional ct As CancellationToken = Nothing) As Task
        If record Is Nothing Then Throw New ArgumentNullException(NameOf(record))
        Dim json As String = BuildDeviceJson(_ownDeviceId, record)
        Return GuardAsync(Async Function()
                              Await _directory.PublishAsync(ExchangeDriveRecordKind.Device, _ownDeviceId, json, 0, ct).ConfigureAwait(False)
                              Return 0
                          End Function, ct)
    End Function

    ''' <summary>Rewrites the standing record when a third of its ttl has passed. Call it every <see cref="RefreshIntervalSeconds"/>
    ''' or more often; returns how many records were rewritten.</summary>
    Public Function RefreshAsync(Optional ct As CancellationToken = Nothing) As Task(Of Integer)
        Return GuardAsync(Function() _directory.RefreshStandingAsync(ct), ct)
    End Function

    ''' <summary>Deletes this device's record (going offline on purpose).</summary>
    Public Function WithdrawOwnDeviceAsync(Optional ct As CancellationToken = Nothing) As Task
        Return GuardAsync(Async Function()
                              Await _directory.WithdrawAsync(ExchangeDriveRecordKind.Device, _ownDeviceId, ct).ConfigureAwait(False)
                              Return 0
                          End Function, ct)
    End Function

    ''' <summary>Reads the account's device records; presence is judged on Drive's clock. This device is left out.</summary>
    Public Function ReadDevicesAsync(Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitDriveDevices)
        Return GuardAsync(Async Function()
                              Dim result As ExchangeDriveDirectoryResult = Await _directory.ReadAsync(ct).ConfigureAwait(False)
                              Dim devices As IReadOnlyList(Of ExchangeKitDriveDevice) = result.Snapshot.Devices.Select(Function(d) New ExchangeKitDriveDevice(d)).ToArray()
                              Return New ExchangeKitDriveDevices(devices, result.SkippedFiles)
                          End Function, ct)
    End Function

    Friend Shared Function BuildDeviceJson(deviceId As String, record As ExchangeKitDriveDeviceRecord) As String
        Dim name As String = ExchangeDeviceDescription.Clip(record.DeviceName, 64)
        If name.Length = 0 Then name = deviceId
        Dim o As New JsonObject()
        o("deviceId") = deviceId
        o("deviceName") = name
        o("product") = ExchangeDeviceDescription.Clip(record.Product, 64)
        o("productVersion") = ExchangeDeviceDescription.Clip(record.ProductVersion, 64)
        o("platform") = ExchangeDeviceDescription.Clip(record.Platform, 32)
        Dim roles As New JsonArray()
        For Each role As String In If(record.Roles, Array.Empty(Of String)())
            If Not String.IsNullOrEmpty(role) Then roles.Add(role)
        Next
        o("roles") = roles
        o("presence") = ExchangeWire.PresenceOnline
        Dim point As Byte() = Nothing
        If Not String.IsNullOrEmpty(record.E2eKem) AndAlso ExchangeDeviceKey.TryParseKem(record.E2eKem, point) Then
            Dim key As New JsonObject()
            key("v") = ExchangeDeviceKey.E2eKeyVersion
            key("kem") = record.E2eKem
            o("e2eKey") = key
        End If
        Dim declared As New JsonArray()
        For Each capability As String In If(record.Capabilities, Array.Empty(Of String)())
            If Not String.IsNullOrEmpty(capability) Then declared.Add(capability)
        Next
        If declared.Count > 0 Then o("capabilities") = declared
        Return o.ToJsonString()
    End Function

    ' ------------------------------------------------------------------------------------------ packets

    ''' <summary>Sends files from disk as one FILES packet: to <paramref name="targetDeviceId"/>, or with no target to every device
    ''' of the account. Payload first, manifest last; a file above <see cref="ResumableThresholdBytes"/> goes up resumably. The
    ''' quota is checked first. Cancelling leaves no manifest, so a half-sent packet is never offered.</summary>
    Public Async Function SendFilesAsync(paths As IReadOnlyList(Of String), Optional targetDeviceId As String = Nothing, Optional targetDeviceName As String = Nothing,
                                         Optional progress As IProgress(Of ExchangeKitDriveProgress) = Nothing,
                                         Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitDriveSendResult)
        If paths Is Nothing OrElse paths.Count = 0 Then Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.BadPacket, "", 0, ExchangeKitDriveFailure.None)
        For Each path As String In paths
            If String.IsNullOrEmpty(path) OrElse Not File.Exists(path) Then Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.FileUnreadable, "", 0, ExchangeKitDriveFailure.None)
        Next
        Dim sources As IReadOnlyList(Of ExchangeDriveSendSource) = paths.Select(Function(p) ExchangeDriveSendSource.FromFile(p)).ToArray()
        Dim report As Action(Of Long, Long) = Nothing
        If progress IsNot Nothing Then report = Sub(done As Long, total As Long) progress.Report(New ExchangeKitDriveProgress(done, total))
        If ct.IsCancellationRequested Then Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.Cancelled, "", 0, ExchangeKitDriveFailure.None)
        Try
            Await _gate.WaitAsync(ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.Cancelled, "", 0, ExchangeKitDriveFailure.None)
        End Try
        Try
            Dim sent As ExchangeDriveSendResult = Await _queue.SendFilesAsync(sources, If(targetDeviceId, ""), If(targetDeviceName, ""), ct, report).ConfigureAwait(False)
            Return New ExchangeKitDriveSendResult(CType(CInt(sent.Outcome), ExchangeKitDriveSendOutcome), sent.PacketId, sent.FreeBytes, ExchangeKitDriveFailure.None)
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.Cancelled, "", 0, ExchangeKitDriveFailure.None)
        Catch ex As ExchangeDriveException
            Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.DriveFailed, "", 0, CType(ex.Failure, ExchangeKitDriveFailure))
        Catch ex As IOException
            Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.FileUnreadable, "", 0, ExchangeKitDriveFailure.None)
        Catch ex As UnauthorizedAccessException
            Return New ExchangeKitDriveSendResult(ExchangeKitDriveSendOutcome.FileUnreadable, "", 0, ExchangeKitDriveFailure.None)
        Finally
            _gate.Release()
        End Try
    End Function

    ''' <summary>Polls the queue (expired packets are dropped on Drive's clock) and lists the FILES packets this device may take:
    ''' addressed to it, or untargeted and not taken yet. Oldest first.</summary>
    Public Function PollAsync(Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitDrivePacket))
        Return GuardAsync(Async Function()
                              Dim listing As ExchangeDriveListing = Await _client.ListAllAsync(ct).ConfigureAwait(False)
                              Dim poll As ExchangeDriveQueuePoll = Await _queue.PollAsync(listing, ct).ConfigureAwait(False)
                              Dim incoming As IReadOnlyList(Of ExchangeDrivePacket) = _queue.IncomingFiles(poll)
                              _listed.Clear()
                              For Each packet As ExchangeDrivePacket In incoming
                                  _listed(packet.PacketId) = packet
                              Next
                              Return CType(incoming.Select(Function(p) New ExchangeKitDrivePacket(p)).ToArray(), IReadOnlyList(Of ExchangeKitDrivePacket))
                          End Function, ct)
    End Function

    ''' <summary>Receives a packet listed by the last <see cref="PollAsync"/> into <paramref name="folder"/>: each file checked for
    ''' size and SHA-256 before it gets its name, a taken name gets a suffix, nothing partial is left; a targeted packet is
    ''' deleted from Drive once every file arrived.</summary>
    Public Async Function ReceiveAsync(packetId As String, folder As String, Optional progress As IProgress(Of ExchangeKitDriveProgress) = Nothing,
                                       Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitDriveReceiveResult)
        If String.IsNullOrEmpty(folder) Then Throw New ArgumentException("a destination folder is required", NameOf(folder))
        Dim report As Action(Of Long, Long) = Nothing
        If progress IsNot Nothing Then report = Sub(done As Long, total As Long) progress.Report(New ExchangeKitDriveProgress(done, total))
        If ct.IsCancellationRequested Then Return New ExchangeKitDriveReceiveResult(ExchangeKitDriveReceiveOutcome.Cancelled, Array.Empty(Of String)(), "", False, ExchangeKitDriveFailure.None)
        Try
            Await _gate.WaitAsync(ct).ConfigureAwait(False)
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Return New ExchangeKitDriveReceiveResult(ExchangeKitDriveReceiveOutcome.Cancelled, Array.Empty(Of String)(), "", False, ExchangeKitDriveFailure.None)
        End Try
        Try
            Dim packet As ExchangeDrivePacket = Nothing
            If packetId Is Nothing OrElse Not _listed.TryGetValue(packetId, packet) Then
                Return New ExchangeKitDriveReceiveResult(ExchangeKitDriveReceiveOutcome.NotFound, Nothing, "", False, ExchangeKitDriveFailure.None)
            End If
            Directory.CreateDirectory(folder)
            Dim got As ExchangeDriveReceiveResult = Await _queue.ReceiveFilesAsync(packet, folder, ct, report).ConfigureAwait(False)
            If got.Succeeded Then _listed.Remove(packetId)
            Return New ExchangeKitDriveReceiveResult(MapReceive(got.Outcome), got.SavedPaths.ToArray(), got.FailedName, got.PacketDeleted, ExchangeKitDriveFailure.None)
        Catch ex As OperationCanceledException When ct.IsCancellationRequested
            Return New ExchangeKitDriveReceiveResult(ExchangeKitDriveReceiveOutcome.Cancelled, Nothing, "", False, ExchangeKitDriveFailure.None)
        Catch ex As ExchangeDriveException
            Dim outcome As ExchangeKitDriveReceiveOutcome = If(ex.Failure = ExchangeDriveFailure.NotFound, ExchangeKitDriveReceiveOutcome.NotFound, ExchangeKitDriveReceiveOutcome.DriveFailed)
            Return New ExchangeKitDriveReceiveResult(outcome, Nothing, "", False, CType(ex.Failure, ExchangeKitDriveFailure))
        Finally
            _gate.Release()
        End Try
    End Function

    Private Shared Function MapReceive(outcome As ExchangeDriveReceiveOutcome) As ExchangeKitDriveReceiveOutcome
        Select Case outcome
            Case ExchangeDriveReceiveOutcome.Received : Return ExchangeKitDriveReceiveOutcome.Received
            Case ExchangeDriveReceiveOutcome.MissingFile : Return ExchangeKitDriveReceiveOutcome.MissingFile
            Case ExchangeDriveReceiveOutcome.Corrupt : Return ExchangeKitDriveReceiveOutcome.Corrupt
            Case Else : Return ExchangeKitDriveReceiveOutcome.NotForThisDevice
        End Select
    End Function

    ''' <summary>Deletes a waiting packet listed by the last <see cref="PollAsync"/>. False when it is not listed.</summary>
    Public Function DeletePacketAsync(packetId As String, Optional ct As CancellationToken = Nothing) As Task(Of Boolean)
        Return GuardAsync(Async Function()
                              Dim packet As ExchangeDrivePacket = Nothing
                              If packetId Is Nothing OrElse Not _listed.TryGetValue(packetId, packet) Then Return False
                              Await _queue.DeletePacketAsync(packet, ct).ConfigureAwait(False)
                              _listed.Remove(packetId)
                              Return True
                          End Function, ct)
    End Function

    ''' <summary>One call at a time; a Drive failure leaves as the public exception, never the internal one.</summary>
    Private Async Function GuardAsync(Of T)(work As Func(Of Task(Of T)), ct As CancellationToken) As Task(Of T)
        Await _gate.WaitAsync(ct).ConfigureAwait(False)
        Try
            Return Await work().ConfigureAwait(False)
        Catch ex As ExchangeDriveException
            Throw New ExchangeKitDriveException(ex)
        Finally
            _gate.Release()
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeKitDriveChannel)
    End Function
End Class
#End If
