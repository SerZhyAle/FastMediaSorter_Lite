Option Strict On

Imports System.IO
Imports System.Net.Http
Imports System.Text
Imports System.Threading

' Public surface for hosts that reference only the package. The exchange implementation stays Friend.

''' <summary>The host's Google desktop OAuth client pair for the Drive app-data channel.</summary>
Public NotInheritable Class ExchangeKitDriveConfig
    Friend ReadOnly Property ClientConfig As ExchangeDriveClientConfig

    Public Sub New(clientId As String, clientSecret As String)
        ClientConfig = New ExchangeDriveClientConfig(clientId, clientSecret)
    End Sub
End Class

''' <summary>How the Drive consent flow ended.</summary>
Public Enum ExchangeKitDriveSignInOutcome
    Signed = ExchangeDriveSignInOutcome.Signed
    NotConfigured = ExchangeDriveSignInOutcome.NotConfigured
    ConsentDenied = ExchangeDriveSignInOutcome.ConsentDenied
    TimedOut = ExchangeDriveSignInOutcome.TimedOut
    NoBrowser = ExchangeDriveSignInOutcome.NoBrowser
    NoPort = ExchangeDriveSignInOutcome.NoPort
    ScopeMismatch = ExchangeDriveSignInOutcome.ScopeMismatch
    TokenRefused = ExchangeDriveSignInOutcome.TokenRefused
    StorageFailed = ExchangeDriveSignInOutcome.StorageFailed
    Offline = ExchangeDriveSignInOutcome.Offline
    AccountRestricted = ExchangeDriveSignInOutcome.AccountRestricted
End Enum

''' <summary>What a host program supplies: its identity and the places it keeps its data.</summary>
Public NotInheritable Class ExchangeKitHost
    ''' <summary>The device record's product value (at most 32 characters).</summary>
    Public Property Product As String = ""
    ''' <summary>The roles the device record announces.</summary>
    Public Property Roles As IReadOnlyList(Of String) = Array.Empty(Of String)()
    ''' <summary>HKCU sub-key of the account values and entries, owned by the host.</summary>
    Public Property RegistryKeyPath As String = ""
    ''' <summary>The folder of the device token, keys and protected Drive token, owned by the host.</summary>
    Public Property SecretsDirectory As String = ""
    ''' <summary>Optional. Drive is dormant without both values of the host's OAuth client pair.</summary>
    Public Property DriveConfig As ExchangeKitDriveConfig
    ''' <summary>Receives diagnostic lines (never a secret).</summary>
    Public Property Log As Action(Of String) = Nothing
    ''' <summary>Whether this host allows account registration through <see cref="ExchangeKitClient.RegisterAsync"/>. True by default.</summary>
    Public Property CanRegister As Boolean = True
End Class

''' <summary>One device of the account as the server lists it.</summary>
Public NotInheritable Class ExchangeKitDevice
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property Product As String
    Public ReadOnly Property Presence As String
    Public ReadOnly Property IsThisDevice As Boolean
    ''' <summary>Another device that takes files (see <see cref="ExchangeKitClient.SendFilesAsync"/>).</summary>
    Public ReadOnly Property CanReceiveFiles As Boolean

    Friend Sub New(record As ExchangeDeviceRecord, isThisDevice As Boolean, Optional serverInboxAvailable As Boolean = True, Optional keyEligible As Boolean = True)
        DeviceId = record.DeviceId
        Name = record.DeviceName
        Product = record.Product
        Presence = record.Presence
        Me.IsThisDevice = isThisDevice
        CanReceiveFiles = serverInboxAvailable AndAlso keyEligible AndAlso Not isThisDevice AndAlso record.Roles IsNot Nothing AndAlso record.Roles.Contains(ExchangeWire.RoleFileInbox) AndAlso
                          record.HasCapability(ExchangeSealedNames.CapabilityE2e)
    End Sub
End Class

''' <summary>How a file delivery ended.</summary>
Public Enum ExchangeKitSendOutcome
    ''' <summary>The server holds the files for the target; delivery was not waited for.</summary>
    Stored = ExchangeFileSendOutcome.Stored
    Delivered = ExchangeFileSendOutcome.Delivered
    Cancelled = ExchangeFileSendOutcome.CancelledByReceiverOrSender
    ''' <summary>The wait ended first. With a transfer id the files may still arrive.</summary>
    TimedOut = ExchangeFileSendOutcome.TimedOutWaiting
    Offline = ExchangeFileSendOutcome.Offline
    UnsupportedByServer = ExchangeFileSendOutcome.UnsupportedByServer
    ''' <summary>The target takes no files, or this device has not seen its key yet.</summary>
    TargetNotEligible = ExchangeFileSendOutcome.TargetNotEligible
    ''' <summary>This device has no usable key: sign in again.</summary>
    MissingOwnKey = ExchangeFileSendOutcome.MissingOwnKey
    TooLarge = ExchangeFileSendOutcome.TooLarge
    ''' <summary>The server refused; see <see cref="ExchangeKitSendResult.RefusalReason"/>.</summary>
    Refused = ExchangeFileSendOutcome.Refused
    ''' <summary>A file could not be read, or the connection broke during the transfer.</summary>
    IOFailed = ExchangeFileSendOutcome.IOFailed
    Protocol = ExchangeFileSendOutcome.Protocol
End Enum

''' <summary>The result of one <see cref="ExchangeKitClient.SendFilesAsync"/>.</summary>
Public NotInheritable Class ExchangeKitSendResult
    Public ReadOnly Property Outcome As ExchangeKitSendOutcome
    ''' <summary>"" when the transfer never started.</summary>
    Public ReadOnly Property TransferId As String
    ''' <summary>The server's reason token, else "".</summary>
    Public ReadOnly Property RefusalReason As String
    Public ReadOnly Property FileCount As Integer
    Public ReadOnly Property TotalBytes As Long

    Friend Sub New(result As ExchangeFileSendResult)
        Outcome = CType(result.Outcome, ExchangeKitSendOutcome)
        TransferId = result.TransferId
        RefusalReason = result.RefusalReason
        FileCount = result.FileCount
        TotalBytes = result.ClearBytes
    End Sub
End Class

''' <summary>FMSWIN-1505 / DEVICE-EXCHANGE 1.55 section 78 item JV: optional non-secret drive metadata carried on
''' `sftp-share` records representing a whole drive or storage volume. Omitted for single shared folders.</summary>
Public NotInheritable Class ExchangeKitResourceDrive

    Public Const DriveTypeFixed As String = ExchangeResourceDrive.DriveTypeFixed
    Public Const DriveTypeRemovable As String = ExchangeResourceDrive.DriveTypeRemovable
    Public Const DriveTypeNetwork As String = ExchangeResourceDrive.DriveTypeNetwork
    Public Const DriveTypeCdRom As String = ExchangeResourceDrive.DriveTypeCdRom
    Public Const DriveTypeRam As String = ExchangeResourceDrive.DriveTypeRam
    Public Const DriveTypeOther As String = ExchangeResourceDrive.DriveTypeOther
    Public Const SpaceRepublishCooldownSeconds As Integer = ExchangeResourceDrive.SpaceRepublishCooldownSeconds
    Public Const SpaceThresholdMinBytes As Long = ExchangeResourceDrive.SpaceThresholdMinBytes
    Public Const SpaceThresholdMaxBytes As Long = ExchangeResourceDrive.SpaceThresholdMaxBytes

    Private ReadOnly _core As ExchangeResourceDrive

    ''' <summary>Canonical single uppercase ASCII letter ("A".."Z"), or "" for non-lettered whole volumes.</summary>
    Public ReadOnly Property Letter As String
        Get
            Return _core.Letter
        End Get
    End Property

    ''' <summary>OS-reported volume label (trimmed, control chars stripped, capped at 64 chars), or "" when unlabeled.</summary>
    Public ReadOnly Property VolumeLabel As String
        Get
            Return _core.VolumeLabel
        End Get
    End Property

    ''' <summary>Closed lowercase ASCII token: fixed, removable, network, cdrom, ram, or other.</summary>
    Public ReadOnly Property DriveType As String
        Get
            Return _core.DriveType
        End Get
    End Property

    ''' <summary>Available free space in bytes (&gt;= 0, clamped &lt;= TotalBytes when both known), or Nothing when unavailable.</summary>
    Public ReadOnly Property FreeBytes As Long?
        Get
            Return _core.FreeBytes
        End Get
    End Property

    ''' <summary>Total volume capacity in bytes (&gt; 0), or Nothing when unavailable.</summary>
    Public ReadOnly Property TotalBytes As Long?
        Get
            Return _core.TotalBytes
        End Get
    End Property

    Public Sub New(Optional letter As String = "",
                   Optional volumeLabel As String = "",
                   Optional driveType As String = DriveTypeOther,
                   Optional freeBytes As Long? = Nothing,
                   Optional totalBytes As Long? = Nothing)
        _core = New ExchangeResourceDrive(letter, volumeLabel, driveType, freeBytes, totalBytes)
    End Sub

    Friend Sub New(core As ExchangeResourceDrive)
        If core Is Nothing Then Throw New ArgumentNullException(NameOf(core))
        _core = core
    End Sub

    Friend Function ToCore() As ExchangeResourceDrive
        Return _core
    End Function

    ''' <summary>Maps System.IO.DriveType to the item JV lowercase ASCII token set.</summary>
    Public Shared Function FromSystemDriveType(driveType As System.IO.DriveType) As String
        Return ExchangeResourceDrive.FromSystemDriveType(driveType)
    End Function

    ''' <summary>True when presence and all non-space fields (letter, volumeLabel, driveType, totalBytes) match.</summary>
    Public Shared Function NonSpaceEquals(a As ExchangeKitResourceDrive, b As ExchangeKitResourceDrive) As Boolean
        Return ExchangeResourceDrive.NonSpaceEquals(a?.ToCore(), b?.ToCore())
    End Function

    ''' <summary>Item JV space-only republish hysteresis check (300 s cooldown plus threshold / &lt;1 GiB 64 MiB step / presence transition).</summary>
    Public Shared Function ShouldRepublishSpaceOnly(lastPublished As ExchangeKitResourceDrive,
                                                    current As ExchangeKitResourceDrive,
                                                    elapsedSinceLastPublish As TimeSpan) As Boolean
        Return ExchangeResourceDrive.ShouldRepublishSpaceOnly(lastPublished?.ToCore(), current?.ToCore(), elapsedSinceLastPublish)
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeKitResourceDrive"
    End Function

End Class

''' <summary>One shared folder of another device of the account.</summary>
Public NotInheritable Class ExchangeKitResource
    Public ReadOnly Property ResourceId As String
    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property DeviceName As String
    Public ReadOnly Property Name As String
    Public ReadOnly Property Kind As String
    Public ReadOnly Property IsOnline As Boolean
    ''' <summary>The folder asks for a PIN at the SFTP sign-in.</summary>
    Public ReadOnly Property RequiresPin As Boolean
    ''' <summary>False for a kind or a protection scheme this kit version cannot open.</summary>
    Public ReadOnly Property CanOpen As Boolean
    ''' <summary>FMSWIN-1338 / DEVICE-EXCHANGE 1.49 item JI: True when deleting a file under this root moves it to the
    ''' producing device's Recycle Bin / trash (and refuses what the bin cannot take); False when absent or permanent.</summary>
    Public ReadOnly Property RecycleBin As Boolean
    ''' <summary>FMSWIN-1505 / DEVICE-EXCHANGE 1.55 item JV: optional non-secret drive metadata for whole drives;
    ''' Nothing for single shared folders and older producers.</summary>
    Public ReadOnly Property Drive As ExchangeKitResourceDrive
    ''' <summary>True when this resource represents a whole drive (item JV <c>drive</c> object present).</summary>
    Public ReadOnly Property IsDrive As Boolean
        Get
            Return Drive IsNot Nothing
        End Get
    End Property

    Friend Sub New(record As ExchangeResourceRecord, deviceName As String, isOnline As Boolean)
        ResourceId = record.ResourceId
        DeviceId = record.DeviceId
        Me.DeviceName = deviceName
        Name = record.Name
        Kind = record.Kind
        Me.IsOnline = isOnline
        RequiresPin = record.IsProtected
        CanOpen = record.IsSupportedKind AndAlso record.CanAuthorize
        RecycleBin = record.RecycleBin
        Drive = If(record.Drive IsNot Nothing, New ExchangeKitResourceDrive(record.Drive), Nothing)
    End Sub
End Class

''' <summary>What an SFTP client needs to open a resource. Holds a password: never log it.</summary>
Public NotInheritable Class ExchangeKitAccess
    ''' <summary>Direct addresses in the producer's order. Empty when the producer has none: use the tunnel.</summary>
    Public ReadOnly Property Hosts As IReadOnlyList(Of String)
    Public ReadOnly Property Port As Integer
    Public ReadOnly Property Username As String
    Public ReadOnly Property Password As String
    ''' <summary>"SHA256:..." of the SSH host key. The client must refuse any other key, direct or tunnelled.</summary>
    Public ReadOnly Property HostKeyFingerprint As String
    ''' <summary>The folder of the resource, from the server's root ("/name").</summary>
    Public ReadOnly Property RootPath As String
    ''' <summary>True: sign in by keyboard-interactive and answer with <see cref="AnswerPinPrompts"/>, not by password.</summary>
    Public ReadOnly Property RequiresPin As Boolean

    Friend Sub New(info As ExchangeAccessInfo, requiresPin As Boolean)
        Hosts = info.Code.Hosts.ToList().AsReadOnly()
        Port = info.Code.Port
        Username = info.Code.Username
        Password = If(info.Code.Password, "")
        HostKeyFingerprint = info.Code.Fingerprint
        RootPath = info.Root
        Me.RequiresPin = requiresPin
    End Sub

    ''' <summary>The answers to the server's keyboard-interactive prompts of a PIN-protected resource, in the prompts' order.
    ''' Nothing when the prompts are not the expected three: then answer nothing, so no secret goes to an unknown question.
    ''' The caller must also refuse a prompt the server asks to echo.</summary>
    Public Function AnswerPinPrompts(prompts As IReadOnlyList(Of String), pin As String) As IReadOnlyList(Of String)
        If Not RequiresPin OrElse String.IsNullOrEmpty(pin) OrElse prompts Is Nothing Then Return Nothing
        If Not prompts.SequenceEqual({"Resource", "Password", "PIN"}, StringComparer.Ordinal) Then Return Nothing
        Return New String() {RootPath.Trim("/"c).Split("/"c)(0), Password, pin}
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeKitAccess"
    End Function
End Class

''' <summary>A loopback port that carries an SFTP connection to one resource through the exchange server. Dispose to close.</summary>
Public NotInheritable Class ExchangeKitTunnel
    Implements IDisposable

    Private ReadOnly _forwarder As ExchangeForwarder

    Friend Sub New(forwarder As ExchangeForwarder)
        _forwarder = forwarder
    End Sub

    Public ReadOnly Property Host As String
        Get
            Return "127.0.0.1"
        End Get
    End Property

    Public ReadOnly Property Port As Integer
        Get
            Return _forwarder.Port
        End Get
    End Property

    ''' <summary>"" before the first connection and after one that opened, else why the last one did not open.</summary>
    Public ReadOnly Property LastFailure As String
        Get
            If _forwarder.ConnectsStarted = 0 OrElse _forwarder.LastOutcome = ExchangeOpenOutcome.Connected Then Return ""
            Return _forwarder.LastOutcome.ToString() & If(_forwarder.LastOutcome = ExchangeOpenOutcome.Refused, ": " & _forwarder.LastRefusal.ToString(), "")
        End Get
    End Property

    Public Sub Dispose() Implements IDisposable.Dispose
        _forwarder.Dispose()
    End Sub
End Class

''' <summary>How a clipboard send or get ended.</summary>
Public Enum ExchangeKitClipboardOutcome
    Done = ExchangeClipboardOutcome.Done
    ''' <summary>A get: the server's clipboard holds nothing.</summary>
    Empty = ExchangeClipboardOutcome.Empty
    ''' <summary>The server refused; see <see cref="ExchangeKitClipboardResult.RefusalReason"/>.</summary>
    Refused = ExchangeClipboardOutcome.Refused
    ''' <summary>The server has no clipboard for this account.</summary>
    NotOffered = ExchangeClipboardOutcome.NotOffered
    Declined = ExchangeClipboardOutcome.Declined
    ''' <summary>Size or hash differs: the value was discarded.</summary>
    Mismatch = ExchangeClipboardOutcome.Mismatch
    ''' <summary>A file of this device could not be read or written.</summary>
    LocalFailure = ExchangeClipboardOutcome.LocalFailure
    ''' <summary>There is nothing valid to send.</summary>
    Invalid = ExchangeClipboardOutcome.Invalid
    ''' <summary>The connection could not be opened, broke, timed out or was cancelled.</summary>
    Transport = ExchangeClipboardOutcome.Transport
    ''' <summary>The server cannot carry protected content; nothing goes in clear.</summary>
    ServerNoE2e = ExchangeClipboardOutcome.ServerNoE2e
    ''' <summary>No usable key on this device, on the other devices or on the value.</summary>
    E2eMissing = ExchangeClipboardOutcome.E2eMissing
    ''' <summary>The sender's key is not the one this device kept for it.</summary>
    KeyChanged = ExchangeClipboardOutcome.KeyChanged
    SealedFailed = ExchangeClipboardOutcome.SealedFailed
    ''' <summary>This device joined after the value was sent; it reads the next one.</summary>
    JoinedLater = ExchangeClipboardOutcome.JoinedLater
    ClearRefused = ExchangeClipboardOutcome.ClearRefused
    NoOtherDevice = ExchangeClipboardOutcome.NoOtherDevice
    ''' <summary>The value is over the clipboard's size limit; nothing was sent.</summary>
    TooLarge = 100
    ''' <summary>The account's directory did not arrive: the server was not reached.</summary>
    Offline = 101
End Enum

''' <summary>What the clipboard value is.</summary>
Public Enum ExchangeKitClipboardKind
    None = 0
    Text = 1
    Image = 2
    File = 3
End Enum

''' <summary>The result of one clipboard send or get. The value members are filled only by a get that is
''' <see cref="ExchangeKitClipboardOutcome.Done"/>. Holds the person's content: never log it.</summary>
Public NotInheritable Class ExchangeKitClipboardResult
    Public ReadOnly Property Outcome As ExchangeKitClipboardOutcome
    ''' <summary>The server's reason token, else "".</summary>
    Public ReadOnly Property RefusalReason As String
    Public ReadOnly Property Kind As ExchangeKitClipboardKind
    ''' <summary>A text value, with LF line ends. Nothing when the value is not text or was saved to a file.</summary>
    Public ReadOnly Property Text As String
    ''' <summary>The bytes of an image value. Nothing otherwise or when it was saved to a file.</summary>
    Public ReadOnly Property Content As Byte()
    ''' <summary>"" unless the value was saved: a file value, or one too large to hold in memory.</summary>
    Public ReadOnly Property FilePath As String
    Public ReadOnly Property MimeType As String
    ''' <summary>The device that sent the value.</summary>
    Public ReadOnly Property SourceDeviceName As String

    Friend Sub New(outcome As ExchangeKitClipboardOutcome, Optional refusalReason As String = "",
                   Optional kind As ExchangeKitClipboardKind = ExchangeKitClipboardKind.None, Optional text As String = Nothing,
                   Optional content As Byte() = Nothing, Optional filePath As String = "", Optional mimeType As String = "",
                   Optional sourceDeviceName As String = "")
        Me.Outcome = outcome
        Me.RefusalReason = refusalReason
        Me.Kind = kind
        Me.Text = text
        Me.Content = content
        Me.FilePath = filePath
        Me.MimeType = mimeType
        Me.SourceDeviceName = sourceDeviceName
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeKitClipboardResult " & Outcome.ToString()
    End Function
End Class

''' <summary>Device exchange client for a package host. The host is process-wide: create one client per process.</summary>
Partial Public NotInheritable Class ExchangeKitClient

    Private Shared ReadOnly DriveHttp As New Lazy(Of HttpClient)(AddressOf ExchangeDriveClient.CreateHttpClient)
    Private ReadOnly _adapter As ExchangeKitHostAdapter
    Private ReadOnly _registryKeyPath As String
    Private ReadOnly _secretsDirectory As String
    Private ReadOnly _ports As ExchangeConsumerPorts
    Private ReadOnly _driveConfig As ExchangeDriveClientConfig
    Private ReadOnly _driveSession As Lazy(Of ExchangeDriveSession)
    Private ReadOnly _driveOperation As New SemaphoreSlim(1, 1)

    Public Sub New(host As ExchangeKitHost)
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        If String.IsNullOrWhiteSpace(host.Product) OrElse String.IsNullOrWhiteSpace(host.RegistryKeyPath) OrElse
           String.IsNullOrWhiteSpace(host.SecretsDirectory) Then
            Throw New ArgumentException("Product, RegistryKeyPath and SecretsDirectory are required", NameOf(host))
        End If
        ' before the ports: their entry store reads the host's places
        Dim adapter As New ExchangeKitHostAdapter(host)
        _adapter = adapter
        _registryKeyPath = adapter.RegistryKeyPath
        _secretsDirectory = adapter.SecretsDirectory
        ExchangeHost.Current = adapter
        Dim entries As New ExchangeEntryStore(New ExchangeRegistrySettings(adapter.RegistryKeyPath), Path.Combine(adapter.SecretsDirectory, "entries"))
        _ports = New ExchangeConsumerPorts With {.Entries = entries, .Log = Sub(line) adapter.Log(line)}
        _driveConfig = adapter.ResolveDriveClient()
        Dim secretsDirectory As String = adapter.SecretsDirectory
        _driveSession = New Lazy(Of ExchangeDriveSession)(
            Function() New ExchangeDriveSession(DriveHttp.Value, New ExchangeDriveTokenStore(secretsDirectory, Nothing), _driveConfig))
        WireCommands()
        WireCircle()
        WireAccessMode()
    End Sub

    ''' <summary>True when the host supplied a complete Drive client pair.</summary>
    Public ReadOnly Property IsDriveConfigured As Boolean
        Get
            Return _driveConfig.IsConfigured
        End Get
    End Property

    ''' <summary>True when a protected refresh token for this client is stored. This makes no network call.</summary>
    Public Function IsDriveSignedIn() As Boolean
        Return IsDriveConfigured AndAlso _driveSession.Value.IsSignedIn()
    End Function

    ''' <summary>Starts consent for Drive app data. The host opens the consent URL and supplies the HTML for the
    ''' loopback callback page. The callback may run off the UI thread and must return before any other Drive operation begins.</summary>
    Public Async Function SignInToDriveAsync(openBrowser As Func(Of String, Boolean), landingHtml As String,
                                             Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitDriveSignInOutcome)
        If Not IsDriveConfigured Then Return ExchangeKitDriveSignInOutcome.NotConfigured
        If openBrowser Is Nothing Then Throw New ArgumentNullException(NameOf(openBrowser))
        Await _driveOperation.WaitAsync(ct).ConfigureAwait(False)
        Try
            Dim outcome = Await _driveSession.Value.SignInAsync(openBrowser, landingHtml,
                                                               ExchangeDriveSession.DefaultConsentWaitSeconds, ct).ConfigureAwait(False)
            Return CType(outcome, ExchangeKitDriveSignInOutcome)
        Finally
            _driveOperation.Release()
        End Try
    End Function

    ''' <summary>Ends this client's Drive sign-in. True when Google confirms revocation.</summary>
    Public Async Function SignOutOfDriveAsync(Optional ct As CancellationToken = Nothing) As Task(Of Boolean)
        If Not IsDriveConfigured Then Return False
        Await _driveOperation.WaitAsync(ct).ConfigureAwait(False)
        Try
            If Not IsDriveSignedIn() Then Return False
            Return Await _driveSession.Value.SignOutAsync(ct).ConfigureAwait(False)
        Finally
            _driveOperation.Release()
        End Try
    End Function

    ''' <summary>FMSWIN-0962: the signed-in Drive as a store for <see cref="ExchangeKitDriveChannel"/>. The token stays inside
    ''' the kit. Requires a Drive sign-in.</summary>
    Public Function GetDriveStore() As ExchangeKitDriveStore
        If Not IsDriveSignedIn() Then Throw New InvalidOperationException("Drive sign-in is required")
        Return ExchangeKitDriveStore.OverDrive(DriveHttp.Value, _driveSession.Value)
    End Function

    ''' <summary>Lists devices in the Drive app-data directory without an exchange server. Supply the host's
    ''' exchange device id to exclude its own record. Requires a Drive sign-in.</summary>
    Public Async Function ListDriveDevicesAsync(Optional ownDeviceId As String = Nothing,
                                                 Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitDevice))
        Await _driveOperation.WaitAsync(ct).ConfigureAwait(False)
        Try
            If Not IsDriveSignedIn() Then Throw New InvalidOperationException("Drive sign-in is required")
            Dim directory As New ExchangeDriveDirectory(New ExchangeDriveClient(DriveHttp.Value, _driveSession.Value),
                                                        If(ownDeviceId, ExchangeIds.NewId()))
            Dim result = Await directory.ReadAsync(ct).ConfigureAwait(False)
            Return result.Snapshot.Devices.Select(Function(d) New ExchangeKitDevice(d, False, serverInboxAvailable:=False)).ToList()
        Finally
            _driveOperation.Release()
        End Try
    End Function

    ''' <summary>The account's devices from the server's directory, this device included.</summary>
    Public Async Function ListDevicesAsync(entryId As String, timeoutMs As Integer,
                                           Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitDevice))
        Dim entry As ExchangeEntry = _ports.Entries.Load().FirstOrDefault(Function(e) String.Equals(e.Id, entryId, StringComparison.Ordinal))
        If entry Is Nothing Then Throw New ArgumentException("no such entry", NameOf(entryId))
        Return Await WithSessionAsync(Of IReadOnlyList(Of ExchangeKitDevice))(entry, ct, Async Function(session)
            Dim answer As ExchangeAgentDirectoryResult = Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim full As ExchangeDirectorySnapshot = session.FullSnapshot()
            If answer.Snapshot Is Nothing OrElse full Is Nothing Then
                Throw New InvalidOperationException("no device list: " & answer.Reply.Kind.ToString())
            End If
            Dim control As ExchangeControlSession = session.LiveControlSession()
            Dim devices As List(Of ExchangeKitDevice) = full.Devices.Select(
                Function(d) New ExchangeKitDevice(d, String.Equals(d.DeviceId, entry.DeviceId, StringComparison.Ordinal),
                                                  serverInboxAvailable:=True,
                                                  keyEligible:=control IsNot Nothing AndAlso Not String.IsNullOrEmpty(control.Sealed.ManualTrustedKeyOf(d.DeviceId)))).ToList()
            Return devices
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>The shared folders of the account's other devices.</summary>
    Public Async Function ListResourcesAsync(entryId As String, timeoutMs As Integer,
                                             Optional ct As CancellationToken = Nothing) As Task(Of IReadOnlyList(Of ExchangeKitResource))
        Return Await WithSessionAsync(Of IReadOnlyList(Of ExchangeKitResource))(EntryOf(entryId), ct, Async Function(session)
            Dim answer As ExchangeAgentDirectoryResult = Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If answer.Snapshot Is Nothing Then Throw New InvalidOperationException("no resource list: " & answer.Reply.Kind.ToString())
            Dim resources As List(Of ExchangeKitResource) = answer.Snapshot.Resources.Select(
                Function(r)
                    Dim device As ExchangeDeviceRecord = answer.Snapshot.Devices.FirstOrDefault(Function(d) String.Equals(d.DeviceId, r.DeviceId, StringComparison.Ordinal))
                    Return New ExchangeKitResource(r, If(device Is Nothing, "", device.DeviceName), device IsNot Nothing AndAlso device.IsOnline)
                End Function).ToList()
            Return resources
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Opens the sealed access of one resource for this device. Throws <see cref="InvalidOperationException"/> with the
    ''' reason token (no access, keys not exchanged, the producer's key changed, ..) when it cannot.</summary>
    ''' <param name="timeoutMs">The longest each of the two waits takes: for the list, then for the producer to seal to this device.</param>
    Public Async Function GetResourceAccessAsync(entryId As String, resourceId As String, timeoutMs As Integer,
                                                 Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitAccess)
        Return Await WithSessionAsync(Of ExchangeKitAccess)(EntryOf(entryId), ct, Async Function(session)
            Dim answer As ExchangeAgentDirectoryResult = Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            If answer.Snapshot Is Nothing Then Throw New InvalidOperationException("no resource list: " & answer.Reply.Kind.ToString())
            Dim record As ExchangeResourceRecord = answer.Snapshot.Resources.FirstOrDefault(Function(r) String.Equals(r.ResourceId, resourceId, StringComparison.Ordinal))
            If record Is Nothing Then Throw New InvalidOperationException("no such resource")
            If Not record.IsSupportedKind OrElse Not record.CanAuthorize Then Throw New InvalidOperationException("this kit version cannot open the resource")
            session.AccessWaitMs = timeoutMs
            Dim access As ExchangeAgentAccessResult = Await session.GetAccessAsync(resourceId, ct).ConfigureAwait(False)
            Dim info As ExchangeAccessInfo = Nothing
            If Not access.Reply.IsOk OrElse Not ExchangeResourceAccess.TryRead(access.AccessJson, record.Name, info) Then
                Throw New InvalidOperationException("no access: " & access.Reply.Kind.ToString() & " " & access.Reply.Error)
            End If
            Return New ExchangeKitAccess(info, record.IsProtected)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>A loopback port to the resource through the exchange server, for when no direct address answers. Nothing is
    ''' asked of the server until the first connection to the port; a refusal shows in <see cref="ExchangeKitTunnel.LastFailure"/>.</summary>
    Public Function OpenTunnel(entryId As String, resourceId As String) As ExchangeKitTunnel
        If Not ExchangeIds.IsValidId(resourceId) Then Throw New ArgumentException("not a resource id", NameOf(resourceId))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim address As ExchangeServerAddress = Nothing
        Dim credentials As ExchangeDeviceCredentials = CredentialsOf(entry, address)
        Dim opener As New ExchangeConnectOpener(_ports.Entries.TransportFor(entry, _ports.Transport), address, entry.Pin,
                                                credentials, _ports.ProductVersion,
                                                ExchangeConnectOpener.Target.Resource, resourceId, "")
        Dim forwarder As New ExchangeForwarder(opener)
        forwarder.Start()
        Return New ExchangeKitTunnel(forwarder)
    End Function

    ''' <summary>Seals files to one other device of the account and uploads them. The target is a device with
    ''' <see cref="ExchangeKitDevice.CanReceiveFiles"/>; folders are not accepted. A file that cannot be read gives
    ''' <see cref="ExchangeKitSendOutcome.IOFailed"/>.</summary>
    ''' <param name="timeoutMs">The longest the wait for the account's directory takes.</param>
    ''' <param name="deliveryTimeoutSeconds">0: return as soon as the server holds the files. Above 0: also wait this long for
    ''' the target to take them.</param>
    ''' <param name="ct">Cancels the upload or the wait; during them the result is <see cref="ExchangeKitSendOutcome.TimedOut"/>.</param>
    Public Async Function SendFilesAsync(entryId As String, targetDeviceId As String, filePaths As IReadOnlyList(Of String), timeoutMs As Integer,
                                         Optional deliveryTimeoutSeconds As Integer = 0,
                                         Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitSendResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Return Await WithSessionAsync(Of ExchangeKitSendResult)(entry, ct, Async Function(session)
            Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
            Dim control As ExchangeControlSession = session.LiveControlSession()
            If control Is Nothing OrElse Not control.Model.HasSnapshot Then
                Return New ExchangeKitSendResult(New ExchangeFileSendResult(ExchangeFileSendOutcome.Offline))
            End If
            Dim sent As ExchangeFileSendResult = Await ExchangeFileSender.SendAsync(
                control, _ports.Entries.DeviceKeysFor(entry.Id), _ports.Log, ExchangeIds.NewId(),
                New TaskCompletionSource(Of String)(TaskCreationOptions.RunContinuationsAsynchronously),
                targetDeviceId, filePaths, deliveryTimeoutSeconds > 0, deliveryTimeoutSeconds, ct).ConfigureAwait(False)
            Return New ExchangeKitSendResult(sent)
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>Puts a text into the account's clipboard, sealed to the account's devices. Line ends are sent as LF.</summary>
    ''' <param name="timeoutMs">The longest the wait for the account's directory takes.</param>
    Public Function SendClipboardTextAsync(entryId As String, text As String, timeoutMs As Integer,
                                           Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitClipboardResult)
        Dim bytes As Byte() = Encoding.UTF8.GetBytes(If(text, "").Replace(vbCrLf, vbLf))
        Return SendClipboardAsync(entryId, ExchangeClipboardKinds.Text, "", "", bytes.LongLength,
                                  Function() New MemoryStream(bytes, False), timeoutMs, ct)
    End Function

    ''' <summary>Puts an encoded picture into the account's clipboard.</summary>
    Public Function SendClipboardImageAsync(entryId As String, content As Byte(), timeoutMs As Integer, Optional mimeType As String = "image/png",
                                            Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitClipboardResult)
        Dim bytes As Byte() = If(content, Array.Empty(Of Byte)())
        Return SendClipboardAsync(entryId, ExchangeClipboardKinds.Image, mimeType, "", bytes.LongLength,
                                  Function() New MemoryStream(bytes, False), timeoutMs, ct)
    End Function

    ''' <summary>Puts one file into the account's clipboard. The file is read as it is sent, never held whole.</summary>
    Public Function SendClipboardFileAsync(entryId As String, filePath As String, timeoutMs As Integer,
                                           Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitClipboardResult)
        Dim size As Long
        Try
            size = New FileInfo(filePath).Length
        Catch ex As Exception When IsFileError(ex)
            Return Task.FromResult(New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.LocalFailure))
        End Try
        Return SendClipboardAsync(entryId, ExchangeClipboardKinds.File, "application/octet-stream",
                                  ExchangeClipboardRules.NameForSend(filePath), size,
                                  Function() New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read), timeoutMs, ct)
    End Function

    ''' <summary>Takes the value of the account's clipboard. A text or a picture comes back in the result; a file (and any value
    ''' too large to hold in memory) is saved into <paramref name="saveFolder"/> under a free name, never over a file. The
    ''' system clipboard is not touched.</summary>
    ''' <param name="timeoutMs">The longest the wait for the account's directory takes.</param>
    Public Async Function GetClipboardAsync(entryId As String, saveFolder As String, timeoutMs As Integer,
                                            Optional ct As CancellationToken = Nothing) As Task(Of ExchangeKitClipboardResult)
        If String.IsNullOrWhiteSpace(saveFolder) Then Throw New ArgumentException("a folder is required", NameOf(saveFolder))
        Dim entry As ExchangeEntry = EntryOf(entryId)
        Dim address As ExchangeServerAddress = Nothing
        Dim credentials As ExchangeDeviceCredentials = CredentialsOf(entry, address)
        Return Await WithSessionAsync(Of ExchangeKitClipboardResult)(entry, ct, Async Function(session)
            Using sealing As ExchangeClipboardSealing = Await SealingOfAsync(session, entry, timeoutMs, ct).ConfigureAwait(False)
                If sealing Is Nothing Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.Offline)
                Dim memory As MemoryStream = Nothing
                Dim part As FileStream = Nothing
                Dim partPath As String = ""
                Try
                    Dim result As ExchangeClipboardResult = Await ExchangeClipboardClient.GetSealedAsync(
                        _ports.Entries.TransportFor(entry, _ports.Transport), address, entry.Pin, credentials, _ports.ProductVersion, "", sealing,
                        Function(payload As ExchangeClipboardSealedPayload, value As ExchangeClipboardValue) As Stream
                            If payload.Size > ExchangeClipboardRules.DefaultMaxBytes Then Return Nothing
                            If payload.Kind <> ExchangeClipboardKinds.File AndAlso payload.Size <= ClipboardMemoryCap Then
                                memory = New MemoryStream(CInt(payload.Size))
                                Return memory
                            End If
                            Try
                                Directory.CreateDirectory(saveFolder)
                                partPath = Path.Combine(saveFolder, ExchangeIds.NewId() & ".part")
                                part = New FileStream(partPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                            Catch ex As Exception When IsFileError(ex)
                                partPath = ""
                            End Try
                            Return part
                        End Function, ct).ConfigureAwait(False)
                    If Not result.IsDone Then Return New ExchangeKitClipboardResult(CType(result.Outcome, ExchangeKitClipboardOutcome), result.RefusalName)

                    Dim opened As ExchangeClipboardSealedPayload = result.Opened
                    Dim kind As ExchangeKitClipboardKind = If(opened.Kind = ExchangeClipboardKinds.Text, ExchangeKitClipboardKind.Text,
                        If(opened.Kind = ExchangeClipboardKinds.Image, ExchangeKitClipboardKind.Image, ExchangeKitClipboardKind.File))
                    Dim device As String = result.Value.SourceDeviceName
                    If part IsNot Nothing Then
                        part.Dispose()
                        Dim finalPath As String = MoveToFreeName(partPath, saveFolder,
                            ExchangeClipboardRules.ReceivedFileName(opened.Name, result.Value.StoredAtUtc, opened.MimeType))
                        If finalPath Is Nothing Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.LocalFailure)
                        partPath = ""
                        Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.Done, kind:=kind, filePath:=finalPath,
                                                              mimeType:=opened.MimeType, sourceDeviceName:=device)
                    End If
                    Dim bytes As Byte() = memory.ToArray()
                    Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.Done, kind:=kind,
                        text:=If(kind = ExchangeKitClipboardKind.Text, Encoding.UTF8.GetString(bytes), Nothing),
                        content:=If(kind = ExchangeKitClipboardKind.Text, Nothing, bytes),
                        mimeType:=opened.MimeType, sourceDeviceName:=device)
                Finally
                    ' an unfinished or refused value leaves nothing on disk
                    part?.Dispose()
                    If partPath.Length > 0 Then
                        Try
                            File.Delete(partPath)
                        Catch ex As Exception When IsFileError(ex)
                            ExchangeHost.Current.Log("Clipboard get: the partial file could not be removed")
                        End Try
                    End If
                End Try
            End Using
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>A text or a picture above this is saved as a file.</summary>
    Private Const ClipboardMemoryCap As Long = 64L * 1024L * 1024L

    Private Async Function SendClipboardAsync(entryId As String, kind As String, mimeType As String, name As String, size As Long,
                                              open As Func(Of Stream), timeoutMs As Integer,
                                              ct As CancellationToken) As Task(Of ExchangeKitClipboardResult)
        Dim entry As ExchangeEntry = EntryOf(entryId)
        If size < 1 Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.Invalid)
        If size > ExchangeClipboardRules.DefaultMaxBytes Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.TooLarge)
        Dim address As ExchangeServerAddress = Nothing
        Dim credentials As ExchangeDeviceCredentials = CredentialsOf(entry, address)
        Return Await WithSessionAsync(Of ExchangeKitClipboardResult)(entry, ct, Async Function(session)
            Using sealing As ExchangeClipboardSealing = Await SealingOfAsync(session, entry, timeoutMs, ct).ConfigureAwait(False)
                If sealing Is Nothing Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.Offline)
                Dim result As ExchangeClipboardResult
                Try
                    ' the sealed box states the clear hash, so it is computed in a first pass
                    Dim sha As String
                    Using first As Stream = open()
                        sha = Await ExchangeClipboardSealing.Sha256HexAsync(first, size, ct).ConfigureAwait(False)
                    End Using
                    If sha Is Nothing Then Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.LocalFailure)
                    Using source As Stream = open()
                        result = Await ExchangeClipboardClient.PutSealedAsync(
                            _ports.Entries.TransportFor(entry, _ports.Transport), address, entry.Pin, credentials, _ports.ProductVersion,
                            kind, mimeType, name, size, sha, source, sealing, ct).ConfigureAwait(False)
                    End Using
                Catch ex As Exception When IsFileError(ex)
                    Return New ExchangeKitClipboardResult(ExchangeKitClipboardOutcome.LocalFailure)
                End Try
                Return New ExchangeKitClipboardResult(CType(result.Outcome, ExchangeKitClipboardOutcome), result.RefusalName)
            End Using
        End Function).ConfigureAwait(False)
    End Function

    ''' <summary>This device's key and the directory of the entry; Nothing when the directory did not arrive. The key is
    ''' disposed with the result, and may be absent: the exchange then answers that it is missing.</summary>
    Private Async Function SealingOfAsync(session As ExchangeEntrySession, entry As ExchangeEntry, timeoutMs As Integer,
                                          ct As CancellationToken) As Task(Of ExchangeClipboardSealing)
        Await DirectoryOfAsync(session, timeoutMs, ct).ConfigureAwait(False)
        Dim control As ExchangeControlSession = session.LiveControlSession()
        If control Is Nothing OrElse Not control.Model.HasSnapshot Then Return Nothing
        Return New ExchangeClipboardSealing(entry.DeviceId, _ports.Entries.DeviceKeysFor(entry.Id).TryLoad(entry.DeviceId),
                                            control.Sealed, ownsKey:=True)
    End Function

    Private Function CredentialsOf(entry As ExchangeEntry, ByRef address As ExchangeServerAddress) As ExchangeDeviceCredentials
        Dim token As String = ""
        If Not entry.TryGetAddress(address) OrElse Not _ports.Entries.TokenStoreFor(entry.Id).TryLoad(entry.DeviceId, token) Then
            Throw New ExchangeKitSignInRequiredException(entry.Id, ExchangeKitSignInRequiredReason.TokenNotAccepted, "no-token")
        End If
        Return New ExchangeDeviceCredentials(entry.DeviceId, token)
    End Function

    ''' <summary>Renames the received file to <paramref name="name"/> or "name (n)"; Nothing when it cannot.</summary>
    Private Shared Function MoveToFreeName(partPath As String, folder As String, name As String) As String
        For n As Integer = 1 To 999
            Dim candidate As String = Path.Combine(folder, If(n = 1, name,
                Path.GetFileNameWithoutExtension(name) & " (" & n.ToString() & ")" & Path.GetExtension(name)))
            If File.Exists(candidate) OrElse Directory.Exists(candidate) Then Continue For
            Try
                File.Move(partPath, candidate)
                Return candidate
            Catch ex As Exception When IsFileError(ex)
                If Not File.Exists(candidate) Then Return Nothing
            End Try
        Next
        Return Nothing
    End Function

    Private Shared Function IsFileError(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
               TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
    End Function

    Private Function EntryOf(entryId As String) As ExchangeEntry
        Dim entry As ExchangeEntry = _ports.Entries.Load().FirstOrDefault(Function(e) String.Equals(e.Id, entryId, StringComparison.Ordinal))
        If entry Is Nothing Then Throw New ArgumentException("no such entry", NameOf(entryId))
        Return entry
    End Function

    ''' <summary>Replaces the underlying TLS transport for unit tests (Lite.Tests / Companion.Tests).</summary>
    Friend Sub SetTransportForTest(transport As IExchangeTransport)
        If transport Is Nothing Then Throw New ArgumentNullException(NameOf(transport))
        _ports.Transport = transport
    End Sub

End Class

''' <summary>Adapts the package consumer's settings and optional Drive client pair to the kit.</summary>
Friend NotInheritable Class ExchangeKitHostAdapter
    Implements IExchangeHost

    Private ReadOnly _host As ExchangeKitHost
    Private ReadOnly _driveConfig As ExchangeDriveClientConfig

    Public Sub New(host As ExchangeKitHost)
        _host = host
        _driveConfig = If(host.DriveConfig?.ClientConfig, New ExchangeDriveClientConfig(Nothing, Nothing))
    End Sub

    Public ReadOnly Property RegistryKeyPath As String Implements IExchangeHost.RegistryKeyPath
        Get
            Return _host.RegistryKeyPath
        End Get
    End Property

    Public ReadOnly Property SecretsDirectory As String Implements IExchangeHost.SecretsDirectory
        Get
            Return _host.SecretsDirectory
        End Get
    End Property

    Public ReadOnly Property Product As String Implements IExchangeHost.Product
        Get
            Return _host.Product
        End Get
    End Property

    Public ReadOnly Property Roles As IReadOnlyList(Of String) Implements IExchangeHost.Roles
        Get
            Return _host.Roles
        End Get
    End Property

    Public ReadOnly Property CanRegister As Boolean Implements IExchangeHost.CanRegister
        Get
            Return _host.CanRegister
        End Get
    End Property

    Public ReadOnly Property DriveUserAgent As String Implements IExchangeHost.DriveUserAgent
        Get
            Return "Sza.ExchangeKit"
        End Get
    End Property

    Public Sub Log(line As String) Implements IExchangeHost.Log
        _host.Log?.Invoke(line)
    End Sub

    Public Function ResolveDriveClient() As ExchangeDriveClientConfig Implements IExchangeHost.ResolveDriveClient
        Return _driveConfig
    End Function

    Public ReadOnly Property UiLanguage As String Implements IExchangeHost.UiLanguage
        Get
            Return String.Empty
        End Get
    End Property

    Public Function ExchangeServerSelected(installDirectory As String) As Boolean Implements IExchangeHost.ExchangeServerSelected
        Return False
    End Function
End Class
