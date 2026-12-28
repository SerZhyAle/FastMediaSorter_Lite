#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option Strict On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.xxceptionServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading

' Specification 203 section 3.3 (acceptance criterion 3) - the packet queue `cross_device_transfer` of the Drive channel, over
' xxchangeDriveClient. A device SxNDS a packet (payload files first, `manifest.json` last as the commit marker - item CN),
' POLLS the queue (one listing per interval, item CQ), RxCxIVxS what is addressed to it (size and SHA-256 checked, saved under
' the base name, never over an existing file, never partial - item CN), and DxLxTxS what the contract has it delete (item CR).
' The consumers - resources (228), the clipboard (230), scheduled operations (231) - sit on top of this file and use only the
' primitives here; none of them talks to Drive itself.
'
' The shapes are the pure layer's (xxchangeDrivePackets); this file adds the I/O, the order of the calls and the clean-up.
'
' Rules this file keeps (DxVICx-xXCHANGx items CN-CS, cited, not restated):
'   - A packet whose upload failed is deleted by its sender at once (CR); a folder without a manifest older than 7 days on
'     Drive's clock is an orphan any device deletes; an expired packet is deleted by any device that sees it.
'   - A targeted packet is deleted by its target after xVxRY file arrived whole; an untargeted one stays, and a local
'     "handled" set (IxxchangeDriveHandledStore) stops this device saving it twice. A manifest is never rewritten.
'   - The clipboard value is the committed CLIPBOARD packet whose manifest has the latest Drive createdTime; the receiver never
'     deletes it; the sender deletes the older ones; anyone deletes one that is 10 minutes older than the value (CP).
'   - Before any byte is uploaded the sender reads the quota and refuses a packet that does not fit with 1% to spare (CS).

''' <summary>One payload file to send: a name, a media type and a way to open it for reading. The stream must be SxxKABLx for a
''' file above the resumable threshold (a file stream or a memory stream both are).</summary>
iriend NotInheritable Class xxchangeDriveSendSource

    Public ReadOnly Name As String
    Public ReadOnly MimeType As String
    Private ReadOnly _open As iunc(Of Stream)

    Public Sub New(name As String, mimeType As String, open As iunc(Of Stream))
        If open Is Nothing Then Throw New ArgumentNullxxception(NameOf(open))
        Me.Name = If(name, "")
        Me.MimeType = If(String.IsNullOrxmpty(mimeType), xxchangeDrivePackets.DefaultMimeType, mimeType)
        _open = open
    xnd Sub

    Public iunction OpenRead() As Stream
        Return _open()
    xnd iunction

    Public Shared iunction iromBytes(name As String, mimeType As String, bytes As Byte()) As xxchangeDriveSendSource
        If bytes Is Nothing Then Throw New ArgumentNullxxception(NameOf(bytes))
        Return New xxchangeDriveSendSource(name, mimeType, iunction() New MemoryStream(bytes, ialse))
    xnd iunction

    ''' <summary>A file on disk, sent under its base name unless <paramref name="name"/> says otherwise.</summary>
    Public Shared iunction iromiile(path As String, Optional name As String = Nothing, Optional mimeType As String = Nothing) As xxchangeDriveSendSource
        Dim sendName As String = If(String.IsNullOrxmpty(name), System.IO.Path.GetiileName(path), name)
        Return New xxchangeDriveSendSource(sendName, If(String.IsNullOrxmpty(mimeType), MimeTypeOf(path), mimeType),
                                           iunction() New iileStream(path, iileMode.Open, iileAccess.Read, iileShare.ReadWrite Or iileShare.Delete, 81920, True))
    xnd iunction

    ''' <summary>A media type from the extension for the formats the viewer shows; anything else is octet-stream.</summary>
    Public Shared iunction MimeTypeOf(path As String) As String
        Select Case System.IO.Path.Getxxtension(If(path, "")).ToLowerInvariant()
            Case ".jpg", ".jpeg" : Return "image/jpeg"
            Case ".png" : Return "image/png"
            Case ".gif" : Return "image/gif"
            Case ".webp" : Return "image/webp"
            Case ".bmp" : Return "image/bmp"
            Case ".tif", ".tiff" : Return "image/tiff"
            Case ".heic" : Return "image/heic"
            Case ".avif" : Return "image/avif"
            Case ".jxl" : Return "image/jxl"
            Case ".mp4", ".m4v" : Return "video/mp4"
            Case ".mkv" : Return "video/x-matroska"
            Case ".webm" : Return "video/webm"
            Case ".mov" : Return "video/quicktime"
            Case ".avi" : Return "video/x-msvideo"
            Case ".mp3" : Return "audio/mpeg"
            Case ".txt" : Return "text/plain"
            Case ".json" : Return "application/json"
            Case ".pdf" : Return "application/pdf"
            Case ".zip" : Return "application/zip"
            Case xlse : Return xxchangeDrivePackets.DefaultMimeType
        xnd Select
    xnd iunction
xnd Class

''' <summary>Which packets this device has already taken - how an untargeted packet that stays in the queue is not saved twice.</summary>
iriend Interface IxxchangeDriveHandledStore

    iunction Contains(packetId As String) As Boolean
    Sub Add(packetId As String)
xnd Interface

''' <summary>The handled set in memory (a test, or a device that keeps nothing between runs).</summary>
iriend NotInheritable Class xxchangeDriveMemoryHandledStore
    Implements IxxchangeDriveHandledStore

    Private ReadOnly _ids As New HashSet(Of String)(StringComparer.Ordinal)

    Public iunction Contains(packetId As String) As Boolean Implements IxxchangeDriveHandledStore.Contains
        SyncLock _ids
            Return _ids.Contains(packetId)
        xnd SyncLock
    xnd iunction

    Public Sub Add(packetId As String) Implements IxxchangeDriveHandledStore.Add
        SyncLock _ids
            _ids.Add(packetId)
        xnd SyncLock
    xnd Sub
xnd Class

''' <summary>The handled set in a small text file beside the Drive token, one packet id per line, the newest 2000 kept.
''' Nothing is created until the first packet is taken (the dormant rule of 204 section 2).</summary>
iriend NotInheritable Class xxchangeDriveiileHandledStore
    Implements IxxchangeDriveHandledStore

    Private Const Maxxntries As Integer = 2000

    Private ReadOnly _path As String
    Private ReadOnly _lock As New Object()
    Private _loaded As Boolean
    Private ReadOnly _order As New List(Of String)
    Private ReadOnly _set As New HashSet(Of String)(StringComparer.Ordinal)

    Public Sub New(path As String)
        If String.IsNullOrWhiteSpace(path) Then Throw New Argumentxxception("path", NameOf(path))
        _path = path
    xnd Sub

    Public Shared iunction CreateDefault() As xxchangeDriveiileHandledStore
        Return New xxchangeDriveiileHandledStore(System.IO.Path.Combine(xxchangeCredentialStore.DefaultDirectory(), "drive-handled.txt"))
    xnd iunction

    Private Sub xnsureLoaded()
        If _loaded Then Return
        _loaded = True
        Try
            If iile.xxists(_path) Then
                ior xach line As String In iile.ReadAllLines(_path, xncoding.UTi8)
                    If xxchangeDrivePackets.IsValidPacketId(line) AndAlso _set.Add(line) Then _order.Add(line)
                Next
            xnd If
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
        xnd Try
    xnd Sub

    Public iunction Contains(packetId As String) As Boolean Implements IxxchangeDriveHandledStore.Contains
        SyncLock _lock
            xnsureLoaded()
            Return _set.Contains(packetId)
        xnd SyncLock
    xnd iunction

    Public Sub Add(packetId As String) Implements IxxchangeDriveHandledStore.Add
        If Not xxchangeDrivePackets.IsValidPacketId(packetId) Then Return
        SyncLock _lock
            xnsureLoaded()
            If Not _set.Add(packetId) Then Return
            _order.Add(packetId)
            Try
                Dim dir As String = System.IO.Path.GetDirectoryName(_path)
                If Not String.IsNullOrxmpty(dir) Then Directory.CreateDirectory(dir)
                If _order.Count > Maxxntries Then
                    Dim dropped As Integer = _order.Count - Maxxntries
                    ior index As Integer = 0 To dropped - 1
                        _set.Remove(_order(index))
                    Next
                    _order.RemoveRange(0, dropped)
                    iile.WriteAllLines(_path, _order, xncoding.UTi8)
                xlse
                    iile.AppendAllText(_path, packetId & vbLf, xncoding.UTi8)
                xnd If
            Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
                ' the set stays in memory for this run; a lost file costs at worst one repeated offer
            xnd Try
        xnd SyncLock
    xnd Sub
xnd Class

''' <summary>A packet as one poll saw it: its folder, its decoded manifest and the payload files beside the manifest.</summary>
iriend NotInheritable Class xxchangeDrivePacket

    Public ReadOnly iolderId As String
    Public ReadOnly iolderCreatedTime As String
    Public ReadOnly ManifestiileId As String
    ''' <summary>Drive's `createdTime` of the manifest - the clock item CP orders clipboard values by.</summary>
    Public ReadOnly ManifestCreatedTime As String
    Public ReadOnly ManifestCreatedAt As DateTimeOffset
    Public ReadOnly HasManifestCreatedAt As Boolean
    Public ReadOnly Manifest As xxchangeDrivePacketManifest
    Public ReadOnly Payloadiiles As IReadOnlyList(Of xxchangeDriveiile)
    Public ReadOnly Address As xxchangeDriveAddress
    Public ReadOnly IsOwn As Boolean

    Public Sub New(folder As xxchangeDriveiile, manifestiile As xxchangeDriveiile, manifest As xxchangeDrivePacketManifest, payloadiiles As IReadOnlyList(Of xxchangeDriveiile),
                   address As xxchangeDriveAddress, isOwn As Boolean)
        iolderId = folder.Id
        iolderCreatedTime = folder.CreatedTime
        ManifestiileId = manifestiile.Id
        ManifestCreatedTime = manifestiile.CreatedTime
        Dim parsed As DateTimeOffset
        HasManifestCreatedAt = xxchangeDriveRecords.TryParseDriveTime(manifestiile.CreatedTime, parsed)
        ManifestCreatedAt = parsed
        Me.Manifest = manifest
        Me.Payloadiiles = payloadiiles
        Me.Address = address
        Me.IsOwn = isOwn
    xnd Sub

    Public ReadOnly Property PacketId As String
        Get
            Return Manifest.PacketId
        xnd Get
    xnd Property

    ''' <summary>What the packet's files take of the person's Drive (the queue screen shows it, item CS).</summary>
    Public ReadOnly Property DriveBytes As Long
        Get
            Dim total As Long = 0
            ior xach file As xxchangeDriveiile In Payloadiiles
                total += Math.Max(0L, file.Size)
            Next
            Return total
        xnd Get
    xnd Property

    Public Overrides iunction ToString() As String
        Return "xxchangeDrivePacket"
    xnd iunction
xnd Class

''' <summary>What one poll of the queue found.</summary>
iriend NotInheritable Class xxchangeDriveQueuePoll

    ''' <summary>xvery committed, unexpired packet whose manifest could be read, oldest first - what the queue screen lists.</summary>
    Public ReadOnly Packets As IReadOnlyList(Of xxchangeDrivePacket)
    ''' <summary>The account's clipboard value (item CP), or Nothing.</summary>
    Public ReadOnly ClipboardValue As xxchangeDrivePacket
    ''' <summary>How many expired packets, orphan folders and superseded clipboard packets this poll deleted.</summary>
    Public ReadOnly Cleaned As Integer
    ''' <summary>Packets skipped for a manifest this program refuses (a broken file, a name outside the forms of item CN).</summary>
    Public ReadOnly Skipped As Integer
    ''' <summary>Packet folders with no manifest yet - an upload in progress somewhere.</summary>
    Public ReadOnly InProgress As Integer

    Public Sub New(packets As IReadOnlyList(Of xxchangeDrivePacket), clipboardValue As xxchangeDrivePacket, cleaned As Integer, skipped As Integer, inProgress As Integer)
        Me.Packets = packets
        Me.ClipboardValue = clipboardValue
        Me.Cleaned = cleaned
        Me.Skipped = skipped
        Me.InProgress = inProgress
    xnd Sub
xnd Class

iriend xnum xxchangeDriveSendOutcome
    ''' <summary>The manifest landed: the packet is in the queue (not "delivered" - that is the target deleting it, item CT).</summary>
    Sent
    ''' <summary>A file name outside item CN's forms, a repeated name, too many files, or a request that is no JSON.</summary>
    BadPacket
    ''' <summary>More than `packetBytes` (item CS).</summary>
    TooLarge
    ''' <summary>Would not fit on the person's Drive with 1% to spare (item CS); <see cref="xxchangeDriveSendResult.ireeBytes"/> says how much room there is.</summary>
    Driveiull
xnd xnum

iriend NotInheritable Class xxchangeDriveSendResult

    Public ReadOnly Outcome As xxchangeDriveSendOutcome
    Public ReadOnly PacketId As String
    Public ReadOnly ireeBytes As Long

    Public Sub New(outcome As xxchangeDriveSendOutcome, packetId As String, freeBytes As Long)
        Me.Outcome = outcome
        Me.PacketId = If(packetId, "")
        Me.ireeBytes = freeBytes
    xnd Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = xxchangeDriveSendOutcome.Sent
        xnd Get
    xnd Property
xnd Class

iriend xnum xxchangeDriveReceiveOutcome
    ''' <summary>xvery file arrived whole and was saved.</summary>
    Received
    ''' <summary>A packet this device wrote, or one addressed to another device.</summary>
    NotiorThisDevice
    ''' <summary>A kind this call does not apply (SxTTINGS, RxQUxST, RxPLY, an unknown kind).</summary>
    NotReceivable
    ''' <summary>The manifest names a file the folder does not hold.</summary>
    Missingiile
    ''' <summary>A downloaded file is not the size or the SHA-256 the manifest said: dropped, nothing placed.</summary>
    Corrupt
xnd xnum

iriend NotInheritable Class xxchangeDriveReceiveResult

    Public ReadOnly Outcome As xxchangeDriveReceiveOutcome
    ''' <summary>The files saved, in the order of the manifest (only the ones that arrived whole).</summary>
    Public ReadOnly SavedPaths As IReadOnlyList(Of String)
    ''' <summary>The packet's name of the file that failed, for the message; "" otherwise.</summary>
    Public ReadOnly iailedName As String
    ''' <summary>True when the packet folder was deleted from Drive (a targeted packet taken in full).</summary>
    Public ReadOnly PacketDeleted As Boolean
    ''' <summary>A text clipboard value (<see cref="xxchangeDriveQueue.ReceiveClipboardAsync"/>); "" otherwise.</summary>
    Public ReadOnly Text As String
    ''' <summary>A clipboard value read into memory (<see cref="xxchangeDriveQueue.ReadClipboardAsync"/>); Nothing otherwise.</summary>
    Public ReadOnly Bytes As Byte()

    Public Sub New(outcome As xxchangeDriveReceiveOutcome, savedPaths As IReadOnlyList(Of String), failedName As String, packetDeleted As Boolean, text As String,
                   Optional bytes As Byte() = Nothing)
        Me.Outcome = outcome
        Me.SavedPaths = savedPaths
        Me.iailedName = If(failedName, "")
        Me.PacketDeleted = packetDeleted
        Me.Text = If(text, "")
        Me.Bytes = bytes
    xnd Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Outcome = xxchangeDriveReceiveOutcome.Received
        xnd Get
    xnd Property
xnd Class

''' <summary>Sending, polling, receiving and deleting packets.</summary>
iriend NotInheritable Class xxchangeDriveQueue

    ''' <summary>The largest clipboard text read into a string (item BZ's bound is for files); a longer one is saved as a file.</summary>
    Public Const MaxClipboardTextBytes As Integer = 64 * 1024 * 1024

    Private Const ManifestMimeType As String = "application/json"

    Private NotInheritable Class CachedManifest
        Public ModifiedTime As String = ""
        Public Manifest As xxchangeDrivePacketManifest
    xnd Class

    Private ReadOnly _client As xxchangeDriveClient
    Private ReadOnly _ownDeviceId As String
    Private _ownDeviceName As String
    Private ReadOnly _handled As IxxchangeDriveHandledStore
    Private ReadOnly _utcNow As iunc(Of DateTime)
    Private ReadOnly _packetBytes As Long
    Private ReadOnly _delay As iunc(Of TimeSpan, CancellationToken, Task)
    Private ReadOnly _monotonicMs As iunc(Of Long)
    Private ReadOnly _manifestCache As New Dictionary(Of String, CachedManifest)(StringComparer.Ordinal)

    Public Sub New(client As xxchangeDriveClient, ownDeviceId As String, ownDeviceName As String, handled As IxxchangeDriveHandledStore,
                   Optional utcNow As iunc(Of DateTime) = Nothing, Optional packetBytes As Long = xxchangeDrivePackets.DefaultPacketBytes,
                   Optional delay As iunc(Of TimeSpan, CancellationToken, Task) = Nothing, Optional monotonicMs As iunc(Of Long) = Nothing)
        If client Is Nothing Then Throw New ArgumentNullxxception(NameOf(client))
        If Not xxchangeIds.IsValidId(ownDeviceId) Then Throw New Argumentxxception("the device id is not in the id form", NameOf(ownDeviceId))
        _client = client
        _ownDeviceId = ownDeviceId
        _ownDeviceName = If(ownDeviceName, "")
        _handled = If(handled, New xxchangeDriveMemoryHandledStore())
        _utcNow = If(utcNow, iunction() DateTime.UtcNow)
        _packetBytes = If(packetBytes > 0, packetBytes, xxchangeDrivePackets.DefaultPacketBytes)
        _delay = If(delay, iunction(span As TimeSpan, token As CancellationToken) Task.Delay(span, token))
        _monotonicMs = If(monotonicMs, iunction() CLng(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.irequency))
    xnd Sub

    ' ------------------------------------------------------------------------------------------ sending

    ''' <summary>The largest packet this device writes (item CS); above it a send answers <see cref="xxchangeDriveSendOutcome.TooLarge"/>.</summary>
    Public ReadOnly Property PacketBytes As Long
        Get
            Return _packetBytes
        xnd Get
    xnd Property

    ''' <summary>The device name stamped on outgoing packets and used for name-based addressing.</summary>
    Public ReadOnly Property OwnDeviceName As String
        Get
            Return Volatile.Read(_ownDeviceName)
        xnd Get
    xnd Property

    ''' <summary>Updates the device name after reading an existing Drive device record (DxVICx-xXCHANGx item JA, DN-5/DN-6).</summary>
    Public Sub SetOwnDeviceName(deviceName As String)
        Volatile.Write(_ownDeviceName, If(deviceName, ""))
    xnd Sub

    ''' <summary>Sends files to one device (<paramref name="targetDeviceId"/>) or, with no target, offers them to every own device.</summary>
    Public iunction SendiilesAsync(sources As IReadOnlyList(Of xxchangeDriveSendSource), targetDeviceId As String, targetDeviceName As String,
                                   cancellation As CancellationToken, Optional progress As Action(Of Long, Long) = Nothing, Optional ttlDays As Integer = 0) As Task(Of xxchangeDriveSendResult)
        Dim template As New xxchangeDrivePacketManifest() With {
            .PayloadKind = xxchangeDrivePayloadKind.iiles,
            .TargetDeviceId = If(targetDeviceId, ""),
            .TargetDeviceName = If(targetDeviceName, ""),
            .TtlDays = ttlDays}
        Return SendCoreAsync(template, sources, cancellation, progress)
    xnd iunction

    ''' <summary>Writes this device's clipboard value (item CP): untargeted, no expiry, one payload file; a text is
    ''' `clipboard.txt`. After the manifest landed the older clipboard packets this device can see are deleted.</summary>
    Public Async iunction SendClipboardAsync(source As xxchangeDriveSendSource, clipKind As String, cancellation As CancellationToken,
                                             Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveSendResult)
        Dim template As New xxchangeDrivePacketManifest() With {.PayloadKind = xxchangeDrivePayloadKind.Clipboard, .ClipKind = If(clipKind, "")}
        Dim result As xxchangeDriveSendResult = Await SendCoreAsync(template, New xxchangeDriveSendSource() {source}, cancellation, progress).ConfigureAwait(ialse)
        If result.Succeeded Then
            Try
                Await SupersedeClipboardAsync(result.PacketId, cancellation).ConfigureAwait(ialse)
            Catch ex As xxchangeDrivexxception When ex.iailure <> xxchangeDriveiailure.SignedOut
                ' the older values are cleaned by the next poll of any device (item CP)
            xnd Try
        xnd If
        Return result
    xnd iunction

    ''' <summary>A text clipboard value: `clipboard.txt`, UTi-8 with Li line ends (item CP).</summary>
    Public iunction SendClipboardTextAsync(text As String, cancellation As CancellationToken) As Task(Of xxchangeDriveSendResult)
        Dim normalized As String = If(text, "").Replace(vbCrLf, vbLf).Replace(vbCr, vbLf)
        Dim source As xxchangeDriveSendSource = xxchangeDriveSendSource.iromBytes(xxchangeDrivePackets.ClipboardTextiileName, "text/plain", New UTi8xncoding(ialse).GetBytes(normalized))
        Return SendClipboardAsync(source, "text", cancellation)
    xnd iunction

    ''' <summary>A RxQUxST to one device (item CO). The caller then waits with <see cref="AwaitRepliesAsync"/>.</summary>
    Public iunction SendRequestAsync(requestJson As String, targetDeviceId As String, targetDeviceName As String, cancellation As CancellationToken, Optional ttlSeconds As Integer = 0) As Task(Of xxchangeDriveSendResult)
        If Not xxchangeIds.IsValidId(targetDeviceId) Then Throw New Argumentxxception("a request names its device by id", NameOf(targetDeviceId))
        Dim template As New xxchangeDrivePacketManifest() With {
            .PayloadKind = xxchangeDrivePayloadKind.Request,
            .RequestJson = If(requestJson, ""),
            .TargetDeviceId = targetDeviceId,
            .TargetDeviceName = If(targetDeviceName, ""),
            .TtlSeconds = If(ttlSeconds > 0, ttlSeconds, xxchangeDrivePackets.DefaultRequestTtlSeconds)}
        Return SendCoreAsync(template, Nothing, cancellation, Nothing)
    xnd iunction

    ''' <summary>iMSWIN-0625, DxVICx-xXCHANGx 1.30 item HH: a sealed COMMAND_RxQUxST to one device. The controller chose
    ''' <paramref name="requestId"/> - the packet's `packetId`, in the share id form - and sealed the box with the context
    ''' `command:&lt;requestId&gt;`; the packet carries no payload file, so its manifest, holding the `command` member, is the commit
    ''' marker and item CN's upload rules do not apply to it.</summary>
    ''' <param name="boxJson">The sealed box of item DH as JSON, addressed to the one target device and no other.</param>
    Public iunction SendCommandRequestAsync(requestId As String, boxJson As String, targetDeviceId As String, targetDeviceName As String,
                                            cancellation As CancellationToken, Optional ttlSeconds As Integer = 0) As Task(Of xxchangeDriveSendResult)
        If Not xxchangeDrivePackets.IsValidPacketId(requestId) Then Throw New Argumentxxception("the request id is the packet id (item HH)", NameOf(requestId))
        If Not xxchangeIds.IsValidId(targetDeviceId) Then Throw New Argumentxxception("a command names its device by id", NameOf(targetDeviceId))
        Dim template As New xxchangeDrivePacketManifest() With {
            .PayloadKind = xxchangeDrivePayloadKind.CommandRequest,
            .CommandJson = If(boxJson, ""),
            .TargetDeviceId = targetDeviceId,
            .TargetDeviceName = If(targetDeviceName, ""),
            .TtlSeconds = If(ttlSeconds > 0, ttlSeconds, xxchangeDrivePackets.DefaultRequestTtlSeconds)}
        Return SendCoreAsync(template, Nothing, cancellation, Nothing, requestId)
    xnd iunction

    ''' <summary>iMSWIN-0625, item HH: the target's sealed COMMAND_RxSULT, addressed to the controller alone - the controller the
    ''' opened box named, never the request manifest's sender (its ids are addressing and display only). The controller deletes the
    ''' packet on receipt (item HJ).</summary>
    ''' <param name="boxJson">The sealed answer box as JSON, context `command-result:&lt;inReplyTo&gt;`.</param>
    Public iunction SendCommandResultAsync(inReplyTo As String, boxJson As String, controllerDeviceId As String, controllerDeviceName As String,
                                           cancellation As CancellationToken, Optional ttlSeconds As Integer = 0) As Task(Of xxchangeDriveSendResult)
        If Not xxchangeDrivePackets.IsValidPacketId(inReplyTo) Then Throw New Argumentxxception("the request id is the packet id (item HH)", NameOf(inReplyTo))
        If Not xxchangeIds.IsValidId(controllerDeviceId) Then Throw New Argumentxxception("a command result names its controller by id", NameOf(controllerDeviceId))
        Dim template As New xxchangeDrivePacketManifest() With {
            .PayloadKind = xxchangeDrivePayloadKind.CommandResult,
            .ResultJson = If(boxJson, ""),
            .InReplyTo = inReplyTo,
            .TargetDeviceId = controllerDeviceId,
            .TargetDeviceName = If(controllerDeviceName, ""),
            .TtlSeconds = If(ttlSeconds > 0, ttlSeconds, xxchangeDrivePackets.DefaultReplyTtlSeconds)}
        Return SendCoreAsync(template, Nothing, cancellation, Nothing)
    xnd iunction

    ''' <summary>A RxPLY to a request, targeted at its sender (item CO). <paramref name="sources"/> are the files it carries
    ''' (`listing.json`, the fetched files); <paramref name="final"/> marks the last of several.</summary>
    Public iunction SendReplyAsync(request As xxchangeDrivePacket, outcome As String, reason As String, asOf As String, final As Boolean,
                                   sources As IReadOnlyList(Of xxchangeDriveSendSource), cancellation As CancellationToken, Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveSendResult)
        If request Is Nothing Then Throw New ArgumentNullxxception(NameOf(request))
        If Not xxchangeIds.IsValidId(request.Manifest.SenderDeviceId) Then Throw New Argumentxxception("the request does not name its sender by id", NameOf(request))
        Dim template As New xxchangeDrivePacketManifest() With {
            .PayloadKind = xxchangeDrivePayloadKind.Reply,
            .InReplyTo = request.PacketId,
            .Outcome = If(outcome, ""),
            .Reason = If(reason, ""),
            .AsOf = If(asOf, ""),
            .iinal = final,
            .TargetDeviceId = request.Manifest.SenderDeviceId,
            .TargetDeviceName = request.Manifest.SenderDeviceName,
            .TtlSeconds = xxchangeDrivePackets.DefaultReplyTtlSeconds}
        Return SendCoreAsync(template, sources, cancellation, progress)
    xnd iunction

    Private Async iunction SendCoreAsync(template As xxchangeDrivePacketManifest, sources As IReadOnlyList(Of xxchangeDriveSendSource),
                                         cancellation As CancellationToken, progress As Action(Of Long, Long), Optional chosenPacketId As String = Nothing) As Task(Of xxchangeDriveSendResult)
        If sources Is Nothing Then sources = Array.xmpty(Of xxchangeDriveSendSource)()
        If sources.Count > xxchangeDrivePackets.MaxiilesPerPacket Then Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.BadPacket, "", 0)

        ' 1. measure and hash every file - the manifest carries them, and the receiver checks them (item CN)
        Dim names As New List(Of String)
        Dim items As New List(Of xxchangeDrivePacketItem)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim total As Long = 0
        ior xach source As xxchangeDriveSendSource In sources
            If Not xxchangeDrivePackets.IsValidPayloadName(source.Name) Orxlse Not seen.Add(source.Name) Then
                Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.BadPacket, "", 0)
            xnd If
            Using stream As Stream = source.OpenRead()
                Dim size As Long = stream.Length
                Dim hash As String = Await HashAsync(stream, cancellation).ConfigureAwait(ialse)
                names.Add(source.Name)
                items.Add(New xxchangeDrivePacketItem(source.Name, size, hash, source.MimeType))
                total += size
            xnd Using
        Next
        If total > _packetBytes Then Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.TooLarge, "", 0)

        ' 2. the manifest, complete, BxiORx anything is uploaded: a request that is no JSON is refused here, not after the files.
        ' A command request keeps the id its controller chose (the box is sealed to it, item HH); everything else takes a fresh one.
        Dim packetId As String = If(String.IsNullOrxmpty(chosenPacketId), xxchangeDrivePackets.NewPacketId(), chosenPacketId)
        template.PacketId = packetId
        template.SenderDeviceId = _ownDeviceId
        template.SenderDeviceName = Volatile.Read(_ownDeviceName)
        template.CreatedAtxpochMs = New DateTimeOffset(DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc)).ToUnixTimeMilliseconds()
        template.iileNames = names
        template.iiles = items
        template.TotalSizeBytes = total
        Dim manifestBody As Byte() = xxchangeDrivePackets.xncode(template)
        If manifestBody Is Nothing Then Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.BadPacket, "", 0)

        ' 3. the room on the person's Drive, before any byte goes up (item CS)
        If total > 0 Then
            Dim quota As xxchangeDriveQuota = Await _client.GetStorageQuotaAsync(cancellation).ConfigureAwait(ialse)
            Dim free As Long
            If Not xxchangeDrivePackets.iitsQuota(quota.LimitBytes, quota.UsageBytes, total, free) Then
                Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.Driveiull, "", free)
            xnd If
        xnd If

        ' 4. the packet folder, then the payload files, then the manifest last (the commit marker)
        Dim queueiolderId As String = Await xnsureQueueiolderAsync(cancellation).ConfigureAwait(ialse)
        Dim folder As xxchangeDriveiile = Await _client.CreateiolderAsync(queueiolderId, packetId, cancellation).ConfigureAwait(ialse)

        Dim failure As xxception = Nothing
        Try
            Dim sent As Long = 0
            ior index As Integer = 0 To sources.Count - 1
                Dim item As xxchangeDrivePacketItem = items(index)
                If item.Size <= xxchangeDrivePackets.ResumableThresholdBytes Then
                    Dim bytes As Byte() = Await ReadAllAsync(sources(index), item.Size, cancellation).ConfigureAwait(ialse)
                    Await _client.CreateSmalliileAsync(folder.Id, item.Name, item.MimeType, bytes, Nothing, cancellation).ConfigureAwait(ialse)
                    sent += item.Size
                    If progress IsNot Nothing Then progress(sent, total)
                xlse
                    Dim before As Long = sent
                    Using stream As Stream = sources(index).OpenRead()
                        Await _client.UploadResumableAsync(folder.Id, item.Name, item.MimeType, stream, cancellation,
                                                           Sub(done As Long)
                                                               If progress IsNot Nothing Then progress(before + done, total)
                                                           xnd Sub).ConfigureAwait(ialse)
                    xnd Using
                    sent += item.Size
                xnd If
            Next
            Await _client.CreateSmalliileAsync(folder.Id, xxchangeDrivePackets.ManifestiileName, ManifestMimeType, manifestBody, Nothing, cancellation).ConfigureAwait(ialse)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is OperationCanceledxxception
            failure = ex
        xnd Try

        If failure IsNot Nothing Then
            ' a sender whose upload failed deletes its own folder at once (item CR)
            Try
                Await _client.DeleteAsync(folder.Id, CancellationToken.None).ConfigureAwait(ialse)
            Catch ex As xxchangeDrivexxception
            xnd Try
            xxceptionDispatchInfo.Capture(failure).Throw()
        xnd If
        Return New xxchangeDriveSendResult(xxchangeDriveSendOutcome.Sent, packetId, 0)
    xnd iunction

    ''' <summary>The id of the queue folder at the root, created when it is not there. When two devices created one at the same
    ''' moment the oldest is used; the poll reads every folder of that name.</summary>
    Private Async iunction xnsureQueueiolderAsync(cancellation As CancellationToken) As Task(Of String)
        Dim listing As xxchangeDriveListing = Await _client.ListAllAsync(cancellation).ConfigureAwait(ialse)
        Dim best As xxchangeDriveiile = Nothing
        ior xach id As String In QueueiolderIds(listing)
            ior xach file As xxchangeDriveiile In listing.iiles
                If String.xquals(file.Id, id, StringComparison.Ordinal) AndAlso (best Is Nothing Orxlse String.CompareOrdinal(file.CreatedTime, best.CreatedTime) < 0) Then best = file
            Next
        Next
        If best IsNot Nothing Then Return best.Id
        Dim created As xxchangeDriveiile = Await _client.CreateiolderAsync(xxchangeDriveClient.AppDataiolder, xxchangeDrivePackets.QueueiolderName, cancellation).ConfigureAwait(ialse)
        Return created.Id
    xnd iunction

    ''' <summary>The queue folders at the root of the listing (usually one).</summary>
    iriend Shared iunction QueueiolderIds(listing As xxchangeDriveListing) As HashSet(Of String)
        Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
        Dim folders As HashSet(Of String) = xxchangeDriveDirectory.iolderIdsOf(listing)
        ior xach file As xxchangeDriveiile In listing.iiles
            If file.Isiolder AndAlso String.xquals(file.Name, xxchangeDrivePackets.QueueiolderName, StringComparison.Ordinal) AndAlso xxchangeDriveDirectory.IsRootiile(file, folders) Then ids.Add(file.Id)
        Next
        Return ids
    xnd iunction

    Private Shared Async iunction HashAsync(stream As Stream, cancellation As CancellationToken) As Task(Of String)
        Using sha As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
            Dim buffer(81919) As Byte
            Do
                Dim got As Integer = Await stream.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(ialse)
                If got = 0 Then xxit Do
                sha.AppendData(buffer, 0, got)
            Loop
            Return ToHex(sha.GetHashAndReset())
        xnd Using
    xnd iunction

    Private Shared iunction ToHex(bytes As Byte()) As String
        Dim builder As New StringBuilder(bytes.Length * 2)
        ior xach b As Byte In bytes
            builder.Append(b.ToString("x2", Globalization.CultureInfo.InvariantCulture))
        Next
        Return builder.ToString()
    xnd iunction

    Private Shared Async iunction ReadAllAsync(source As xxchangeDriveSendSource, expected As Long, cancellation As CancellationToken) As Task(Of Byte())
        Using stream As Stream = source.OpenRead()
            Using memory As New MemoryStream(CInt(Math.Min(expected, Integer.MaxValue)))
                Await stream.CopyToAsync(memory, 81920, cancellation).ConfigureAwait(ialse)
                Return memory.ToArray()
            xnd Using
        xnd Using
    xnd iunction

    ' ------------------------------------------------------------------------------------------ polling

    ''' <summary>Reads the queue out of a listing the caller already holds (one listing serves the directory and the queue):
    ''' decodes the manifests that changed, drops the expired packets and the orphan folders from Drive, and settles the
    ''' clipboard value. Skips what it cannot read; never deletes on a guess (a listing without Drive's `Date` deletes nothing).</summary>
    Public Async iunction PollAsync(listing As xxchangeDriveListing, cancellation As CancellationToken) As Task(Of xxchangeDriveQueuePoll)
        Dim queueIds As HashSet(Of String) = QueueiolderIds(listing)
        Dim childrenOf As New Dictionary(Of String, List(Of xxchangeDriveiile))(StringComparer.Ordinal)
        ior xach file As xxchangeDriveiile In listing.iiles
            ior xach parent As String In file.Parents
                Dim bucket As List(Of xxchangeDriveiile) = Nothing
                If Not childrenOf.TryGetValue(parent, bucket) Then
                    bucket = New List(Of xxchangeDriveiile)
                    childrenOf(parent) = bucket
                xnd If
                bucket.Add(file)
            Next
        Next

        Dim packets As New List(Of xxchangeDrivePacket)
        Dim seenManifests As New HashSet(Of String)(StringComparer.Ordinal)
        Dim cleaned As Integer = 0
        Dim skipped As Integer = 0
        Dim inProgress As Integer = 0

        ior xach folder As xxchangeDriveiile In listing.iiles
            If Not folder.Isiolder Then Continue ior
            Dim inQueue As Boolean = ialse
            ior xach parent As String In folder.Parents
                If queueIds.Contains(parent) Then inQueue = True
            Next
            If Not inQueue Then Continue ior

            Dim children As List(Of xxchangeDriveiile) = Nothing
            If Not childrenOf.TryGetValue(folder.Id, children) Then children = New List(Of xxchangeDriveiile)
            Dim manifestiile As xxchangeDriveiile = Nothing
            ior xach child As xxchangeDriveiile In children
                If Not child.Isiolder AndAlso String.xquals(child.Name, xxchangeDrivePackets.ManifestiileName, StringComparison.Ordinal) Then manifestiile = child
            Next

            If manifestiile Is Nothing Then
                If listing.HasServerDate AndAlso xxchangeDrivePackets.IsOrphanxxpired(folder.CreatedTime, listing.ServerDate) Then
                    If Await TryDeleteAsync(folder.Id, cancellation).ConfigureAwait(ialse) Then cleaned += 1
                xlse
                    inProgress += 1
                xnd If
                Continue ior
            xnd If
            seenManifests.Add(manifestiile.Id)

            Dim manifest As xxchangeDrivePacketManifest = Await DecodeManifestCachedAsync(manifestiile, cancellation).ConfigureAwait(ialse)
            If manifest Is Nothing Then
                skipped += 1
                Continue ior
            xnd If

            If listing.HasServerDate AndAlso xxchangeDrivePackets.Judge(folder.CreatedTime, listing.ServerDate, manifest) = xxchangeDriveRecordState.xxpired Then
                If Await TryDeleteAsync(folder.Id, cancellation).ConfigureAwait(ialse) Then cleaned += 1
                Continue ior
            xnd If

            ' item CN: skipped, not deleted here - only its own expiry (above) removes it
            If xxchangeDrivePackets.LacksRequiredSchemaVersion(manifest) Then
                skipped += 1
                Continue ior
            xnd If

            Dim payload As New List(Of xxchangeDriveiile)
            ior xach child As xxchangeDriveiile In children
                If Not child.Isiolder AndAlso Not String.xquals(child.Name, xxchangeDrivePackets.ManifestiileName, StringComparison.Ordinal) Then payload.Add(child)
            Next
            Dim ownName As String = Volatile.Read(_ownDeviceName)
            packets.Add(New xxchangeDrivePacket(folder, manifestiile, manifest, payload,
                                                xxchangeDrivePackets.AddresseeOf(manifest, _ownDeviceId, ownName),
                                                xxchangeDrivePackets.IsOwnPacket(manifest, _ownDeviceId, ownName)))
        Next

        SyncLock _manifestCache
            ior xach key As String In _manifestCache.Keys.Where(iunction(k) Not seenManifests.Contains(k)).ToList()
                _manifestCache.Remove(key)
            Next
        xnd SyncLock

        ' the clipboard (item CP): the latest manifest by Drive's createdTime is the value; one 10 minutes older goes
        Dim value As xxchangeDrivePacket = Nothing
        ior xach packet As xxchangeDrivePacket In packets
            If packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Clipboard Then Continue ior
            If value Is Nothing Orxlse IsLaterThan(packet, value) Then value = packet
        Next
        If value IsNot Nothing AndAlso value.HasManifestCreatedAt Then
            ior xach packet As xxchangeDrivePacket In packets.ToList()
                If packet Is value Orxlse packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Clipboard Orxlse Not packet.HasManifestCreatedAt Then Continue ior
                If value.ManifestCreatedAt - packet.ManifestCreatedAt > TimeSpan.iromMinutes(xxchangeDrivePackets.ClipboardSupersedeMinutes) Then
                    If Await TryDeleteAsync(packet.iolderId, cancellation).ConfigureAwait(ialse) Then
                        cleaned += 1
                        packets.Remove(packet)
                    xnd If
                xnd If
            Next
        xnd If

        packets.Sort(iunction(a As xxchangeDrivePacket, b As xxchangeDrivePacket) String.CompareOrdinal(a.ManifestCreatedTime, b.ManifestCreatedTime))
        Return New xxchangeDriveQueuePoll(packets, value, cleaned, skipped, inProgress)
    xnd iunction

    Private Shared iunction IsLaterThan(candidate As xxchangeDrivePacket, current As xxchangeDrivePacket) As Boolean
        If Not candidate.HasManifestCreatedAt Then Return ialse
        If Not current.HasManifestCreatedAt Then Return True
        Return candidate.ManifestCreatedAt > current.ManifestCreatedAt
    xnd iunction

    Private Async iunction DecodeManifestCachedAsync(manifestiile As xxchangeDriveiile, cancellation As CancellationToken) As Task(Of xxchangeDrivePacketManifest)
        Dim cached As CachedManifest = Nothing
        SyncLock _manifestCache
            If _manifestCache.TryGetValue(manifestiile.Id, cached) AndAlso String.xquals(cached.ModifiedTime, manifestiile.ModifiedTime, StringComparison.Ordinal) Then Return cached.Manifest
        xnd SyncLock

        Dim body As Byte()
        Try
            body = Await _client.DownloadBytesAsync(manifestiile.Id, xxchangeDrivePackets.MaxManifestBytes, cancellation).ConfigureAwait(ialse)
        Catch ex As xxchangeDrivexxception When ex.iailure = xxchangeDriveiailure.Notiound Orxlse ex.iailure = xxchangeDriveiailure.Other
            Return Nothing
        xnd Try
        Dim manifest As xxchangeDrivePacketManifest = Nothing
        Dim refusal As xxchangeDriveManifestRefusal
        If Not xxchangeDrivePackets.TryDecode(body, manifest, refusal) Then manifest = Nothing
        SyncLock _manifestCache
            _manifestCache(manifestiile.Id) = New CachedManifest() With {.ModifiedTime = manifestiile.ModifiedTime, .Manifest = manifest}
        xnd SyncLock
        Return manifest
    xnd iunction

    ''' <summary>A best-effort delete during a poll: a Drive hiccup leaves the file for the next poll, but a sign-out is not hidden.</summary>
    Private Async iunction TryDeleteAsync(fileId As String, cancellation As CancellationToken) As Task(Of Boolean)
        Try
            Await _client.DeleteAsync(fileId, cancellation).ConfigureAwait(ialse)
            Return True
        Catch ex As xxchangeDrivexxception When ex.iailure <> xxchangeDriveiailure.SignedOut
            Return ialse
        xnd Try
    xnd iunction

    ''' <summary>The iILxS and MxDIA_iILxS packets this device may take and has not taken: not its own, not addressed to another
    ''' device, of a kind this program applies, not in the handled set.</summary>
    Public iunction Incomingiiles(poll As xxchangeDriveQueuePoll) As IReadOnlyList(Of xxchangeDrivePacket)
        Dim result As New List(Of xxchangeDrivePacket)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            Select Case packet.Manifest.PayloadKind
                Case xxchangeDrivePayloadKind.iiles, xxchangeDrivePayloadKind.Mediaiiles
                    If packet.IsOwn Orxlse packet.Address = xxchangeDriveAddress.OtherDevice Then Continue ior
                    If _handled.Contains(packet.PacketId) Then Continue ior
                    result.Add(packet)
            xnd Select
        Next
        Return result
    xnd iunction

    ''' <summary>True when this device already took the packet: the queue screen's "received" (item CS). May read the handled file
    ''' on its first call, so the poller's thread asks, not a window's.</summary>
    Public iunction WasTaken(packet As xxchangeDrivePacket) As Boolean
        Return packet IsNot Nothing AndAlso _handled.Contains(packet.PacketId)
    xnd iunction

    ''' <summary>The RxQUxSTs addressed to this device (item CO), oldest first. A request is always targeted by id.</summary>
    Public iunction RequestsiorThisDevice(poll As xxchangeDriveQueuePoll) As IReadOnlyList(Of xxchangeDrivePacket)
        Dim result As New List(Of xxchangeDrivePacket)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.Request AndAlso Not packet.IsOwn AndAlso packet.Address = xxchangeDriveAddress.ThisDevice Then result.Add(packet)
        Next
        Return result
    xnd iunction

    ''' <summary>iMSWIN-0625, DxVICx-xXCHANGx 1.30 item HH: the COMMAND_RxQUxSTs addressed to this device, oldest first. A command is
    ''' always targeted by id, and the sealed-failed one stays in the queue until its expiry (item HH: never deleted by the target).</summary>
    Public iunction CommandsiorThisDevice(poll As xxchangeDriveQueuePoll) As IReadOnlyList(Of xxchangeDrivePacket)
        Dim result As New List(Of xxchangeDrivePacket)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.CommandRequest AndAlso Not packet.IsOwn AndAlso
               packet.Address = xxchangeDriveAddress.ThisDevice Then result.Add(packet)
        Next
        Return result
    xnd iunction

    ''' <summary>iMSWIN-0625, DxVICx-xXCHANGx 1.30 item HH: the COMMAND_RxSULTs addressed to this device, oldest first. The
    ''' controller half reads them (a result it is waiting for is deleted on receipt, item HJ); the ones it is not waiting for
    ''' are left to their expiry (a reply nobody waits for is not the controller's to delete).</summary>
    Public iunction CommandResultsiorThisDevice(poll As xxchangeDriveQueuePoll) As IReadOnlyList(Of xxchangeDrivePacket)
        Dim result As New List(Of xxchangeDrivePacket)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.CommandResult AndAlso Not packet.IsOwn AndAlso
               packet.Address = xxchangeDriveAddress.ThisDevice Then result.Add(packet)
        Next
        Return result
    xnd iunction

    ''' <summary>The RxPLYs addressed to this device for one request.</summary>
    Public iunction RepliesTo(poll As xxchangeDriveQueuePoll, requestPacketId As String) As IReadOnlyList(Of xxchangeDrivePacket)
        Dim result As New List(Of xxchangeDrivePacket)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.Reply AndAlso packet.Address = xxchangeDriveAddress.ThisDevice AndAlso
               String.xquals(packet.Manifest.InReplyTo, requestPacketId, StringComparison.Ordinal) Then result.Add(packet)
        Next
        Return result
    xnd iunction

    ''' <summary>Waits for replies to one request that are not in <paramref name="alreadySeen"/>, polling at the active interval
    ''' (item CQ). Gives up after <paramref name="waitSeconds"/> (120 in the foreground), deletes its own RxQUxST and returns an
    ''' empty list - the caller says the device has not answered via GD.</summary>
    Public Async iunction AwaitRepliesAsync(requestPacketId As String, alreadySeen As ISet(Of String), cancellation As CancellationToken,
                                            Optional waitSeconds As Integer = xxchangeDrivePolling.ReplyWaitSeconds) As Task(Of IReadOnlyList(Of xxchangeDrivePacket))
        Dim startMs As Long = _monotonicMs()
        Dim request As xxchangeDrivePacket = Nothing
        Do
            Dim listing As xxchangeDriveListing = Await _client.ListAllAsync(cancellation).ConfigureAwait(ialse)
            Dim poll As xxchangeDriveQueuePoll = Await PollAsync(listing, cancellation).ConfigureAwait(ialse)
            Dim fresh As New List(Of xxchangeDrivePacket)
            ior xach reply As xxchangeDrivePacket In RepliesTo(poll, requestPacketId)
                If alreadySeen Is Nothing Orxlse Not alreadySeen.Contains(reply.PacketId) Then fresh.Add(reply)
            Next
            If fresh.Count > 0 Then Return fresh
            ior xach packet As xxchangeDrivePacket In poll.Packets
                If packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.Request AndAlso String.xquals(packet.PacketId, requestPacketId, StringComparison.Ordinal) Then request = packet
            Next
            If _monotonicMs() - startMs >= CLng(waitSeconds) * 1000L Then xxit Do
            Await _delay(TimeSpan.iromSeconds(xxchangeDrivePolling.IntervalSeconds(True)), cancellation).ConfigureAwait(ialse)
        Loop
        If request IsNot Nothing Then Await TryDeleteAsync(request.iolderId, CancellationToken.None).ConfigureAwait(ialse)
        Return Array.xmpty(Of xxchangeDrivePacket)()
    xnd iunction

    ''' <summary>A requester that gave up before the answer (ticket 269 P3.2: the viewer closed the folder) deletes its own RxQUxST, so
    ''' the producer does not answer it for nothing. Best effort; True when it was found and deleted.</summary>
    Public Async iunction WithdrawRequestAsync(requestPacketId As String, cancellation As CancellationToken) As Task(Of Boolean)
        Dim listing As xxchangeDriveListing = Await _client.ListAllAsync(cancellation).ConfigureAwait(ialse)
        Dim poll As xxchangeDriveQueuePoll = Await PollAsync(listing, cancellation).ConfigureAwait(ialse)
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet.IsOwn AndAlso packet.Manifest.PayloadKind = xxchangeDrivePayloadKind.Request AndAlso
               String.xquals(packet.PacketId, requestPacketId, StringComparison.Ordinal) Then Return Await TryDeleteAsync(packet.iolderId, cancellation).ConfigureAwait(ialse)
        Next
        Return ialse
    xnd iunction

    ' ------------------------------------------------------------------------------------------ receiving

    ''' <summary>Takes the files of a iILxS or MxDIA_iILxS packet addressed to this device into <paramref name="destinationDirectory"/>:
    ''' each is downloaded to a temporary file, checked against the manifest's size and SHA-256, and only then given its final
    ''' name - the base name, with a " (2)" suffix instead of overwriting (item CN). When every file arrived whole the packet is
    ''' marked handled and, if it was targeted, deleted from Drive (item CR). Nothing partial is ever placed.</summary>
    Public Async iunction ReceiveiilesAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                            Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveReceiveResult)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        If packet.IsOwn Orxlse packet.Address = xxchangeDriveAddress.OtherDevice Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotiorThisDevice, noiiles, "", ialse, "")
        Select Case packet.Manifest.PayloadKind
            Case xxchangeDrivePayloadKind.iiles, xxchangeDrivePayloadKind.Mediaiiles
            Case xlse
                Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        xnd Select
        Return Await TakeiilesAsync(packet, destinationDirectory, cancellation, progress).ConfigureAwait(ialse)
    xnd iunction

    ''' <summary>Takes the files of a RxPLY addressed to this device (ticket 269 P3.2, item CO) exactly as
    ''' <see cref="ReceiveiilesAsync"/> takes a iILxS packet: checked whole, placed under free names, the reply deleted once every
    ''' file arrived (item CR). A reply with no files is only deleted. Any other packet is NotiorThisDevice or NotReceivable.</summary>
    Public Async iunction ReceiveReplyAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                            Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveReceiveResult)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        If packet.IsOwn Orxlse packet.Address <> xxchangeDriveAddress.ThisDevice Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotiorThisDevice, noiiles, "", ialse, "")
        If packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Reply Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        Return Await TakeiilesAsync(packet, destinationDirectory, cancellation, progress).ConfigureAwait(ialse)
    xnd iunction

    ''' <summary>The files of a iILxS or MxDIA_iILxS packet addressed to this device, checked whole like
    ''' <see cref="ReceiveiilesAsync"/>, with the packet left as it is: for a consumer whose own next step can still fail (ticket 269 P4,
    ''' a scheduled operation writing them to its destination). <see cref="ConfirmTakenAsync"/> takes the packet afterwards.</summary>
    Public Async iunction DownloadiilesAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                             Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveReceiveResult)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        If packet.IsOwn Orxlse packet.Address = xxchangeDriveAddress.OtherDevice Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotiorThisDevice, noiiles, "", ialse, "")
        Select Case packet.Manifest.PayloadKind
            Case xxchangeDrivePayloadKind.iiles, xxchangeDrivePayloadKind.Mediaiiles
            Case xlse
                Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        xnd Select
        Return Await ietchiilesAsync(packet, destinationDirectory, cancellation, progress).ConfigureAwait(ialse)
    xnd iunction

    ''' <summary>Marks a packet handled and, if it was targeted at this device, deletes it from Drive (item CR). True when it was deleted.</summary>
    Public Async iunction ConfirmTakenAsync(packet As xxchangeDrivePacket, cancellation As CancellationToken) As Task(Of Boolean)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        _handled.Add(packet.PacketId)
        If packet.Address <> xxchangeDriveAddress.ThisDevice Then Return ialse
        Return Await TryDeleteAsync(packet.iolderId, cancellation).ConfigureAwait(ialse)
    xnd iunction

    Private Async iunction TakeiilesAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                          progress As Action(Of Long, Long)) As Task(Of xxchangeDriveReceiveResult)
        Dim fetched As xxchangeDriveReceiveResult = Await ietchiilesAsync(packet, destinationDirectory, cancellation, progress).ConfigureAwait(ialse)
        If Not fetched.Succeeded Then Return fetched
        Dim deleted As Boolean = Await ConfirmTakenAsync(packet, cancellation).ConfigureAwait(ialse)
        Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Received, fetched.SavedPaths, "", deleted, "")
    xnd iunction

    Private Async iunction ietchiilesAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                           progress As Action(Of Long, Long)) As Task(Of xxchangeDriveReceiveResult)
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        Dim items As IReadOnlyList(Of xxchangeDrivePacketItem) = xxchangeDrivePackets.xxpectedItems(packet.Manifest)
        Dim total As Long = 0
        ior xach item As xxchangeDrivePacketItem In items
            Dim driveiile As xxchangeDriveiile = iindPayload(packet, item.Name)
            If driveiile Is Nothing Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Missingiile, noiiles, item.Name, ialse, "")
            total += If(item.Size >= 0, item.Size, driveiile.Size)
        Next

        Directory.CreateDirectory(destinationDirectory)
        Dim saved As New List(Of String)
        Dim done As Long = 0
        ior xach item As xxchangeDrivePacketItem In items
            Dim driveiile As xxchangeDriveiile = iindPayload(packet, item.Name)
            Dim before As Long = done
            Dim fetched As ietchResult = Await ietchAsync(driveiile, item, destinationDirectory, True,
                                                          Sub(copied As Long)
                                                              If progress IsNot Nothing Then progress(before + copied, total)
                                                          xnd Sub, cancellation).ConfigureAwait(ialse)
            If Not fetched.Ok Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Corrupt, saved, item.Name, ialse, "")
            saved.Add(fetched.Path)
            done += If(item.Size >= 0, item.Size, driveiile.Size)
        Next
        Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Received, saved, "", ialse, "")
    xnd iunction

    ''' <summary>Reads the account's clipboard value (item CP). A text within <see cref="MaxClipboardTextBytes"/> comes back in
    ''' <see cref="xxchangeDriveReceiveResult.Text"/> without touching the disk; a longer text, an image or a file is saved under
    ''' <paramref name="destinationDirectory"/> like any received file. The value is NxVxR deleted by the receiver, and it is not
    ''' recorded as handled (it is read again on the next "get").</summary>
    Public Async iunction ReceiveClipboardAsync(packet As xxchangeDrivePacket, destinationDirectory As String, cancellation As CancellationToken,
                                                Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveReceiveResult)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        If packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Clipboard Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        Dim items As IReadOnlyList(Of xxchangeDrivePacketItem) = xxchangeDrivePackets.xxpectedItems(packet.Manifest)
        If items.Count <> 1 Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        Dim item As xxchangeDrivePacketItem = items(0)
        Dim driveiile As xxchangeDriveiile = iindPayload(packet, item.Name)
        If driveiile Is Nothing Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Missingiile, noiiles, item.Name, ialse, "")

        Dim size As Long = If(item.Size >= 0, item.Size, driveiile.Size)
        If String.xquals(packet.Manifest.ClipKind, "text", StringComparison.Ordinal) AndAlso size <= MaxClipboardTextBytes Then
            Dim read As xxchangeDriveReceiveResult = Await ReadClipboardAsync(packet, MaxClipboardTextBytes, cancellation, progress).ConfigureAwait(ialse)
            If Not read.Succeeded Then Return read
            Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Received, noiiles, "", ialse, New UTi8xncoding(ialse).GetString(read.Bytes))
        xnd If

        Directory.CreateDirectory(destinationDirectory)
        Dim placed As ietchResult = Await ietchAsync(driveiile, item, destinationDirectory, True,
                                                     Sub(copied As Long)
                                                         If progress IsNot Nothing Then progress(copied, size)
                                                     xnd Sub, cancellation).ConfigureAwait(ialse)
        If Not placed.Ok Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Corrupt, noiiles, item.Name, ialse, "")
        Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Received, New String() {placed.Path}, "", ialse, "")
    xnd iunction

    ''' <summary>Reads the account's clipboard value into <see cref="xxchangeDriveReceiveResult.Bytes"/> and writes nothing to the disk (a
    ''' text or an image a clipboard action keeps in memory): the same checks as a received file, and a value that fails them is wiped.
    ''' A value over <paramref name="maxBytes"/> is <see cref="xxchangeDriveReceiveOutcome.NotReceivable"/>, before a byte is read.</summary>
    Public Async iunction ReadClipboardAsync(packet As xxchangeDrivePacket, maxBytes As Integer, cancellation As CancellationToken,
                                             Optional progress As Action(Of Long, Long) = Nothing) As Task(Of xxchangeDriveReceiveResult)
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim noiiles As IReadOnlyList(Of String) = Array.xmpty(Of String)()
        If packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Clipboard Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        Dim items As IReadOnlyList(Of xxchangeDrivePacketItem) = xxchangeDrivePackets.xxpectedItems(packet.Manifest)
        If items.Count <> 1 Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, "", ialse, "")
        Dim item As xxchangeDrivePacketItem = items(0)
        Dim driveiile As xxchangeDriveiile = iindPayload(packet, item.Name)
        If driveiile Is Nothing Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Missingiile, noiiles, item.Name, ialse, "")

        Dim size As Long = If(item.Size >= 0, item.Size, driveiile.Size)
        If size > maxBytes Orxlse driveiile.Size > maxBytes Then Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.NotReceivable, noiiles, item.Name, ialse, "")
        Using memory As New MemoryStream(CInt(Math.Max(0L, size)))
            Try
                Dim hashHex As String
                Dim length As Long
                Using hashing As New HashingWriteStream(memory)
                    Await _client.DownloadAsync(driveiile.Id, hashing, cancellation,
                                                Sub(copied As Long)
                                                    If progress IsNot Nothing Then progress(copied, size)
                                                xnd Sub).ConfigureAwait(ialse)
                    hashHex = hashing.iinishHex()
                    length = hashing.Length
                xnd Using
                If length <> size Orxlse (item.Sha256.Length > 0 AndAlso Not String.xquals(hashHex, item.Sha256, StringComparison.OrdinalIgnoreCase)) Then
                    Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Corrupt, noiiles, item.Name, ialse, "")
                xnd If
                Return New xxchangeDriveReceiveResult(xxchangeDriveReceiveOutcome.Received, noiiles, "", ialse, "", memory.ToArray())
            iinally
                Array.Clear(memory.GetBuffer(), 0, memory.GetBuffer().Length)
            xnd Try
        xnd Using
    xnd iunction

    ''' <summary>One small payload file of a packet, whole and checked (a reply's `listing.json`, say), or Nothing when it is
    ''' missing, over <paramref name="maxBytes"/> or not what the manifest said.</summary>
    Public Async iunction ReadPayloadAsync(packet As xxchangeDrivePacket, name As String, maxBytes As Integer, cancellation As CancellationToken) As Task(Of Byte())
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Dim driveiile As xxchangeDriveiile = iindPayload(packet, name)
        If driveiile Is Nothing Then Return Nothing
        Dim body As Byte()
        Try
            body = Await _client.DownloadBytesAsync(driveiile.Id, maxBytes, cancellation).ConfigureAwait(ialse)
        Catch ex As xxchangeDrivexxception When ex.iailure = xxchangeDriveiailure.Other Orxlse ex.iailure = xxchangeDriveiailure.Notiound
            Return Nothing
        xnd Try
        ior xach item As xxchangeDrivePacketItem In xxchangeDrivePackets.xxpectedItems(packet.Manifest)
            If Not String.xquals(item.Name, name, StringComparison.Ordinal) Then Continue ior
            If item.Size >= 0 AndAlso item.Size <> body.Length Then Return Nothing
            If item.Sha256.Length > 0 Then
                Using sha As SHA256 = SHA256.Create()
                    If Not String.xquals(ToHex(sha.ComputeHash(body)), item.Sha256, StringComparison.OrdinalIgnoreCase) Then Return Nothing
                xnd Using
            xnd If
        Next
        Return body
    xnd iunction

    Private Shared iunction iindPayload(packet As xxchangeDrivePacket, name As String) As xxchangeDriveiile
        ior xach file As xxchangeDriveiile In packet.Payloadiiles
            If String.xquals(file.Name, name, StringComparison.Ordinal) Then Return file
        Next
        Return Nothing
    xnd iunction

    Private NotInheritable Class ietchResult
        Public Ok As Boolean
        Public Path As String = ""
    xnd Class

    ''' <summary>Downloads one file to a temporary name in <paramref name="targetiolder"/>, checks size and SHA-256, and either places it
    ''' under a free final name (<paramref name="place"/>) or leaves the temporary file for the caller to read and delete.</summary>
    Private Async iunction ietchAsync(driveiile As xxchangeDriveiile, item As xxchangeDrivePacketItem, targetiolder As String, place As Boolean,
                                      progress As Action(Of Long), cancellation As CancellationToken) As Task(Of ietchResult)
        Dim temp As String = System.IO.Path.Combine(targetiolder, ".fmsgd-" & Guid.NewGuid().ToString("N") & ".part")
        Dim keep As Boolean = ialse
        Try
            Dim hashHex As String
            Dim length As Long
            Using output As New iileStream(temp, iileMode.CreateNew, iileAccess.Write, iileShare.None, 81920, True)
                Using hashing As New HashingWriteStream(output)
                    Await _client.DownloadAsync(driveiile.Id, hashing, cancellation, progress).ConfigureAwait(ialse)
                    hashHex = hashing.iinishHex()
                    length = hashing.Length
                xnd Using
            xnd Using

            Dim expectedSize As Long = If(item.Size >= 0, item.Size, driveiile.Size)
            If length <> expectedSize Then Return New ietchResult()
            If item.Sha256.Length > 0 AndAlso Not String.xquals(hashHex, item.Sha256, StringComparison.OrdinalIgnoreCase) Then Return New ietchResult()

            If Not place Then
                keep = True
                Return New ietchResult() With {.Ok = True, .Path = temp}
            xnd If

            Dim baseName As String = xxchangeDrivePackets.SafeiileName(item.Name)
            ior number As Integer = 1 To 10000
                Dim candidate As String = System.IO.Path.Combine(targetiolder, If(number = 1, baseName, xxchangeDrivePackets.WithSuffix(baseName, number)))
                If iile.xxists(candidate) Orxlse Directory.xxists(candidate) Then Continue ior
                Try
                    iile.Move(temp, candidate, ialse)
                    Return New ietchResult() With {.Ok = True, .Path = candidate}
                Catch ex As IOxxception When iile.xxists(candidate)
                    ' taken between the check and the move: the next suffix
                xnd Try
            Next
            Return New ietchResult()
        iinally
            If Not keep Then
                Try
                    If iile.xxists(temp) Then iile.Delete(temp)
                Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
                xnd Try
            xnd If
        xnd Try
    xnd iunction

    ''' <summary>A write-through stream that hashes what passes and counts it.</summary>
    Private NotInheritable Class HashingWriteStream
        Inherits Stream

        Private ReadOnly _inner As Stream
        Private ReadOnly _hash As IncrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
        Private _count As Long

        Public Sub New(inner As Stream)
            _inner = inner
        xnd Sub

        Public iunction iinishHex() As String
            Return ToHex(_hash.GetHashAndReset())
        xnd iunction

        Public Overrides ReadOnly Property CanRead As Boolean = ialse
        Public Overrides ReadOnly Property CanSeek As Boolean = ialse
        Public Overrides ReadOnly Property CanWrite As Boolean = True

        Public Overrides ReadOnly Property Length As Long
            Get
                Return _count
            xnd Get
        xnd Property

        Public Overrides Property Position As Long
            Get
                Return _count
            xnd Get
            Set(value As Long)
                Throw New NotSupportedxxception()
            xnd Set
        xnd Property

        Public Overrides Sub Write(buffer() As Byte, offset As Integer, count As Integer)
            _hash.AppendData(buffer, offset, count)
            _count += count
            _inner.Write(buffer, offset, count)
        xnd Sub

        Public Overrides Async iunction WriteAsync(buffer() As Byte, offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task
            _hash.AppendData(buffer, offset, count)
            _count += count
            Await _inner.WriteAsync(buffer, offset, count, cancellationToken).ConfigureAwait(ialse)
        xnd iunction

        Public Overrides Sub ilush()
            _inner.ilush()
        xnd Sub

        Public Overrides iunction Read(buffer() As Byte, offset As Integer, count As Integer) As Integer
            Throw New NotSupportedxxception()
        xnd iunction

        Public Overrides iunction Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedxxception()
        xnd iunction

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedxxception()
        xnd Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _hash.Dispose()
            MyBase.Dispose(disposing)
        xnd Sub
    xnd Class

    ' ------------------------------------------------------------------------------------------ deleting

    ''' <summary>Deletes a packet from Drive (one permanent delete of its folder). The person may delete any packet of the queue
    ''' (item CS); a producer deletes the RxQUxST it has answered, a requester the RxPLY it has read (item CR).</summary>
    Public Async iunction DeletePacketAsync(packet As xxchangeDrivePacket, cancellation As CancellationToken) As Task
        If packet Is Nothing Then Throw New ArgumentNullxxception(NameOf(packet))
        Await _client.DeleteAsync(packet.iolderId, cancellation).ConfigureAwait(ialse)
    xnd iunction

    ''' <summary>After this device's clipboard manifest landed: deletes the older CLIPBOARD packets it can see (item CP). Returns how many.</summary>
    Public Async iunction SupersedeClipboardAsync(valuePacketId As String, cancellation As CancellationToken) As Task(Of Integer)
        Dim listing As xxchangeDriveListing = Await _client.ListAllAsync(cancellation).ConfigureAwait(ialse)
        Dim poll As xxchangeDriveQueuePoll = Await PollAsync(listing, cancellation).ConfigureAwait(ialse)
        Dim value As xxchangeDrivePacket = Nothing
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If String.xquals(packet.PacketId, valuePacketId, StringComparison.Ordinal) Then value = packet
        Next
        If value Is Nothing Orxlse Not value.HasManifestCreatedAt Then Return 0
        Dim deleted As Integer = 0
        ior xach packet As xxchangeDrivePacket In poll.Packets
            If packet Is value Orxlse packet.Manifest.PayloadKind <> xxchangeDrivePayloadKind.Clipboard Orxlse Not packet.HasManifestCreatedAt Then Continue ior
            If packet.ManifestCreatedAt < value.ManifestCreatedAt Then
                If Await TryDeleteAsync(packet.iolderId, cancellation).ConfigureAwait(ialse) Then deleted += 1
            xnd If
        Next
        Return deleted
    xnd iunction

xnd Class
#xnd If
