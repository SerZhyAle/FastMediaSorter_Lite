#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports Microsoft.Win32

' Ticket 180 section 3. The account entry of this Windows user: which server, which login, the pin, the device id and
' name. None of it is secret (the token is, and it lives in ExchangeCredentialStore under DPAPI).
'
' The values are kept beside the product's other settings (the host's registry key, IExchangeHost.RegistryKeyPath;
' the hive the VB SaveSetting/GetSetting calls of both programs use) under names of their own. They are NEVER added to
' the log package's allow-list (LogPackage.SafeSettingNames): a new setting is withheld from a report until someone adds
' it on purpose, and these are the kind that should stay withheld.
'
' Dormant rule (204 section 2): reading opens a key read-only and creates nothing; the device id is created when the
' first account is configured (EnsureDeviceId from the enrollment), not at start.

''' <summary>A string store, injectable. Reading never creates a key or a value.</summary>
Friend Interface IExchangeSettingsPort
    ''' <summary>The value, or "" when it is absent.</summary>
    Function GetValue(name As String) As String
    Sub SetValue(name As String, value As String)
    Sub DeleteValue(name As String)
End Interface

Friend NotInheritable Class ExchangeRegistrySettings
    Implements IExchangeSettingsPort

    Private ReadOnly _keyPath As String

    Public Sub New(Optional keyPath As String = Nothing)
        _keyPath = If(keyPath, "")
    End Sub

    Private ReadOnly Property KeyPath As String
        Get
            Return If(_keyPath.Length > 0, _keyPath, ExchangeHost.Current.RegistryKeyPath)
        End Get
    End Property

    Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(KeyPath, False)
                If key Is Nothing Then Return ""
                Dim v As Object = key.GetValue(name, "")
                Return If(TryCast(v, String), "")
            End Using
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
            Return ""
        End Try
    End Function

    Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(KeyPath)
            key.SetValue(name, value, RegistryValueKind.String)
        End Using
    End Sub

    Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(KeyPath, True)
                If key IsNot Nothing Then key.DeleteValue(name, False)
            End Using
        Catch ex As Exception When TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IO.IOException
        End Try
    End Sub
End Class

''' <summary>What the account entry holds about the certificate (item D of section 14.3): a leaf the platform validates is
''' recorded as such and not pinned; one it does not is pinned after the user accepted its fingerprint.</summary>
Friend Enum ExchangeCertificateKind
    ''' <summary>Nothing recorded yet.</summary>
    None = 0
    ''' <summary>Validated by the platform trust store: no pin (a renewal must not lock the device out).</summary>
    CaSigned = 1
    ''' <summary>Self-signed or a private CA: pinned.</summary>
    Pinned = 2
End Enum

''' <summary>The account entry. Immutable.</summary>
Friend NotInheritable Class ExchangeAccount

    Public ReadOnly Server As String
    Public ReadOnly Login As String
    Public ReadOnly Pin As String
    Public ReadOnly KeyPin As String
    Public ReadOnly Certificate As ExchangeCertificateKind
    Public ReadOnly DeviceId As String
    Public ReadOnly DeviceName As String
    ''' <summary>The `accountKind` the server last named ("" when it named none).</summary>
    Public ReadOnly AccountKind As String

    Public Sub New(server As String, login As String, pin As String, certificate As ExchangeCertificateKind, deviceId As String, deviceName As String, Optional keyPin As String = "", Optional accountKind As String = "")
        Me.AccountKind = If(accountKind, "")
        Me.Server = If(server, "")
        Me.Login = If(login, "")
        Me.Pin = If(pin, "")
        Me.KeyPin = If(ExchangeTrust.IsFingerprint(keyPin), keyPin, "")
        Me.Certificate = certificate
        Me.DeviceId = If(deviceId, "")
        Me.DeviceName = If(deviceName, "")
    End Sub

    ''' <summary>The address, or False when the stored text does not parse (a hand-edited value reaches nothing).</summary>
    Public Function TryGetAddress(ByRef address As ExchangeServerAddress) As Boolean
        Return ExchangeServerAddress.TryParse(Server, address)
    End Function

    Public Function WithPin(newPin As String, kind As ExchangeCertificateKind, Optional newKeyPin As String = "") As ExchangeAccount
        Return New ExchangeAccount(Server, Login, newPin, kind, DeviceId, DeviceName, newKeyPin, AccountKind)
    End Function

    Public Function WithDeviceName(name As String) As ExchangeAccount
        Return New ExchangeAccount(Server, Login, Pin, Certificate, DeviceId, name, KeyPin, AccountKind)
    End Function

    Public ReadOnly Property IsGuest As Boolean
        Get
            Return String.Equals(AccountKind, "guest", StringComparison.Ordinal)
        End Get
    End Property

    Public Function WithAccountKind(value As String) As ExchangeAccount
        Return New ExchangeAccount(Server, Login, Pin, Certificate, DeviceId, DeviceName, KeyPin, value)
    End Function

    ''' <summary>The login and the server are not secrets, but the text still names no member.</summary>
    Public Overrides Function ToString() As String
        Return "ExchangeAccount"
    End Function

End Class

Friend NotInheritable Class ExchangeAccountStore

    Friend Const DeviceIdName As String = "Exchange_DeviceId"
    Friend Const DeviceNameName As String = "Exchange_DeviceName"
    Friend Const ServerName As String = "Exchange_AccountServer"
    Friend Const LoginName As String = "Exchange_AccountLogin"
    Friend Const PinName As String = "Exchange_AccountPin"
    Friend Const KeyPinName As String = "Exchange_AccountKeyPin"
    Friend Const CertificateName As String = "Exchange_AccountCertificate"
    Friend Const AccountKindName As String = "Exchange_AccountKind"
    ''' <summary>"1" once the person disconnected the account of a server that runs on this very PC: the local join (this PC enrolling itself
    ''' in that server) does not run again by itself, or "Disconnect" would be undone at the next start. An explicit sign-in clears it.</summary>
    Friend Const LocalJoinDeclinedName As String = "Exchange_LocalJoinDeclined"

    ''' <summary>Every value this store owns, so a test can assert that a dormant run wrote none of them.</summary>
    Friend Shared ReadOnly AllNames As String() = {DeviceIdName, DeviceNameName, ServerName, LoginName, PinName, KeyPinName, CertificateName, AccountKindName, LocalJoinDeclinedName, DeviceIdOwnerName}
    ''' <summary>Which account the device id was last saved for, as a digest of server and login (FMSWIN-1446). It outlives
    ''' <see cref="Forget"/> like the id itself, so a join that cannot be retried knows whether the id is safe to offer.</summary>
    Friend Const DeviceIdOwnerName As String = "Exchange_DeviceIdOwner"

    Private ReadOnly _port As IExchangeSettingsPort

    Public Sub New(port As IExchangeSettingsPort)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Public Shared Function CreateDefault() As ExchangeAccountStore
        Return New ExchangeAccountStore(New ExchangeRegistrySettings())
    End Function

    ''' <summary>The account entry, or Nothing when none is configured. A pure read.</summary>
    Public Function Load() As ExchangeAccount
        Dim server As String = _port.GetValue(ServerName)
        Dim login As String = _port.GetValue(LoginName)
        Dim deviceId As String = _port.GetValue(DeviceIdName)
        If server.Length = 0 OrElse login.Length = 0 OrElse Not ExchangeIds.IsValidId(deviceId) Then Return Nothing
        Dim kind As ExchangeCertificateKind = ExchangeCertificateKind.None
        Select Case _port.GetValue(CertificateName)
            Case "ca-signed" : kind = ExchangeCertificateKind.CaSigned
            Case "pinned" : kind = ExchangeCertificateKind.Pinned
        End Select
        Dim pin As String = _port.GetValue(PinName)
        If Not ExchangeTrust.IsFingerprint(pin) Then pin = ""
        Return New ExchangeAccount(server, login, pin, kind, deviceId, _port.GetValue(DeviceNameName), _port.GetValue(KeyPinName), _port.GetValue(AccountKindName))
    End Function

    Public Function IsConfigured() As Boolean
        Return Load() IsNot Nothing
    End Function

    ''' <summary>The stored device id, or a fresh one that is NOT stored: an enrollment that fails leaves no value behind, and a
    ''' successful one saves the id with the account entry (<see cref="Save"/>).</summary>
    Public Function ProposeDeviceId() As String
        Dim id As String = _port.GetValue(DeviceIdName)
        Return If(ExchangeIds.IsValidId(id), id, ExchangeIds.NewId())
    End Function

    ''' <summary>True when the stored device id was last saved for this account of this server (by server+login or login+pin digest).
    ''' False for an id saved before the digest was kept (FMSWIN-1446) or retired after leaving a circle / revocation (DEVICE-EXCHANGE 1.63 item KC).</summary>
    Public Function IsDeviceIdOwnedBy(server As String, login As String, Optional pin As String = "") As Boolean
        Dim stored As String = _port.GetValue(DeviceIdOwnerName)
        If String.IsNullOrEmpty(stored) OrElse String.Equals(stored, RefusedOwner, StringComparison.Ordinal) OrElse
           stored.StartsWith(RetiredOwnerPrefix, StringComparison.Ordinal) Then Return False
        Dim serverDigest As String = OwnerDigest(server, login)
        Dim pinDigest As String = PinOwnerDigest(pin, login)
        For Each part As String In stored.Split("|"c)
            If String.Equals(part, serverDigest, StringComparison.Ordinal) Then Return True
            If pinDigest.Length > 0 AndAlso String.Equals(part, pinDigest, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    ''' <summary>The server refused the stored id as another account's during a join that could not be repeated (FMSWIN-1446): the next
    ''' such join takes a new one. The next saved account clears the mark.</summary>
    Public Sub MarkDeviceIdRefused()
        _port.SetValue(DeviceIdOwnerName, RefusedOwner)
    End Sub

    ''' <summary>Retires <paramref name="deviceId"/> for this account after leaving a circle, Undo, or device-revoked (DEVICE-EXCHANGE 1.63 item KC).
    ''' The next explicit re-join mints a fresh (deviceId, e2eKey) and best-effort revokes this prior id. Saving a new account clears the marker.</summary>
    Public Sub RetireDeviceId(server As String, login As String, pin As String, deviceId As String)
        If Not ExchangeIds.IsValidId(deviceId) Then
            MarkDeviceIdRefused()
            Return
        End If
        Dim serverDigest As String = OwnerDigest(server, login)
        Dim pinDigest As String = PinOwnerDigest(pin, login)
        Dim stamp As String = If(pinDigest.Length > 0, serverDigest & "|" & pinDigest, serverDigest)
        _port.SetValue(DeviceIdOwnerName, RetiredOwnerPrefix & deviceId & "|" & stamp)
    End Sub

    ''' <summary>Reads the retired device id if the current marker matches this account (by server+login or login+pin digest).</summary>
    Public Function TryGetRetiredDeviceIdFor(server As String, login As String, pin As String, ByRef retiredDeviceId As String) As Boolean
        retiredDeviceId = ""
        Dim stored As String = _port.GetValue(DeviceIdOwnerName)
        If String.IsNullOrEmpty(stored) OrElse Not stored.StartsWith(RetiredOwnerPrefix, StringComparison.Ordinal) Then Return False
        Dim parts As String() = stored.Split("|"c)
        If parts.Length < 3 OrElse Not ExchangeIds.IsValidId(parts(1)) Then Return False
        Dim serverDigest As String = OwnerDigest(server, login)
        Dim pinDigest As String = PinOwnerDigest(pin, login)
        For i As Integer = 2 To parts.Length - 1
            If String.Equals(parts(i), serverDigest, StringComparison.Ordinal) OrElse
               (pinDigest.Length > 0 AndAlso String.Equals(parts(i), pinDigest, StringComparison.Ordinal)) Then
                retiredDeviceId = parts(1)
                Return True
            End If
        Next
        Return False
    End Function

    Public Function IsDeviceIdRefused() As Boolean
        Dim stored As String = _port.GetValue(DeviceIdOwnerName)
        Return String.Equals(stored, RefusedOwner, StringComparison.Ordinal) OrElse
               stored.StartsWith(RetiredOwnerPrefix, StringComparison.Ordinal)
    End Function

    Private Const RefusedOwner As String = "refused"
    Private Const RetiredOwnerPrefix As String = "retired|"

    Private Shared Function OwnerDigest(server As String, login As String) As String
        Dim account As String = If(server, "").ToLowerInvariant() & vbLf & If(login, "").ToLowerInvariant()
        Using sha As System.Security.Cryptography.SHA256 = System.Security.Cryptography.SHA256.Create()   ' the core package also builds for net48
            Return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(account))).Replace("-", "")
        End Using
    End Function

    Private Shared Function PinOwnerDigest(pin As String, login As String) As String
        If Not ExchangeTrust.IsFingerprint(pin) Then Return ""
        Dim account As String = "pin" & vbLf & pin & vbLf & If(login, "").Trim().ToLowerInvariant()
        Using sha As System.Security.Cryptography.SHA256 = System.Security.Cryptography.SHA256.Create()   ' the core package also builds for net48
            Return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(account))).Replace("-", "")
        End Using
    End Function

    ''' <summary>The device id of this Windows user, created once on first use (a Windows user is a device).</summary>
    Public Function EnsureDeviceId() As String
        Dim id As String = _port.GetValue(DeviceIdName)
        If ExchangeIds.IsValidId(id) Then Return id
        id = ExchangeIds.NewId()
        _port.SetValue(DeviceIdName, id)
        Return id
    End Function

    Public Sub Save(account As ExchangeAccount)
        _port.SetValue(DeviceIdName, account.DeviceId)
        _port.SetValue(DeviceNameName, account.DeviceName)
        _port.SetValue(ServerName, account.Server)
        _port.SetValue(LoginName, account.Login)
        Dim serverDigest As String = OwnerDigest(account.Server, account.Login)
        Dim pinDigest As String = PinOwnerDigest(account.Pin, account.Login)
        _port.SetValue(DeviceIdOwnerName, If(pinDigest.Length > 0, serverDigest & "|" & pinDigest, serverDigest))
        _port.SetValue(PinName, account.Pin)
        _port.SetValue(KeyPinName, account.KeyPin)
        _port.SetValue(CertificateName, If(account.Certificate = ExchangeCertificateKind.CaSigned, "ca-signed", If(account.Certificate = ExchangeCertificateKind.Pinned, "pinned", "")))
        WriteAccountKind(account.AccountKind)
        ' an account is configured again: whatever the person declined before is over
        _port.DeleteValue(LocalJoinDeclinedName)
    End Sub

    ''' <summary>Keeps what a `welcome` said about this device's account. Writes only on a change.</summary>
    Public Sub RecordAccountKind(deviceId As String, kind As String)
        Dim current As ExchangeAccount = Load()
        If current Is Nothing OrElse Not String.Equals(current.DeviceId, deviceId, StringComparison.Ordinal) OrElse
           String.Equals(current.AccountKind, If(kind, ""), StringComparison.Ordinal) Then Return
        WriteAccountKind(kind)
    End Sub

    Private Sub WriteAccountKind(kind As String)
        If String.IsNullOrEmpty(kind) Then _port.DeleteValue(AccountKindName) Else _port.SetValue(AccountKindName, kind)
    End Sub

    ''' <summary>True when the person disconnected the local account on purpose: the local join stays out of it.</summary>
    Public Function LocalJoinDeclined() As Boolean
        Return String.Equals(_port.GetValue(LocalJoinDeclinedName), "1", StringComparison.Ordinal)
    End Function

    Public Sub SetLocalJoinDeclined(declined As Boolean)
        If declined Then _port.SetValue(LocalJoinDeclinedName, "1") Else _port.DeleteValue(LocalJoinDeclinedName)
    End Sub

    ''' <summary>"Disconnect": the entry is forgotten. The device id stays and is offered first to the next enrollment: coming back to the same
    ''' account rotates the token instead of adding a second device. Another account of the same server refuses it (the server keeps it in the
    ''' old one), and the agent then takes a new id (FMSWIN-0751).</summary>
    Public Sub Forget()
        For Each name As String In {DeviceNameName, ServerName, LoginName, PinName, KeyPinName, CertificateName, AccountKindName}
            _port.DeleteValue(name)
        Next
    End Sub

    ''' <summary>Pairs the entry's accepted leaf with its key; a renewal updates only this entry (19 AY).</summary>
    Public Function TransportFor(account As ExchangeAccount, inner As IExchangeTransport) As IExchangeTransport
        Dim persisted As ExchangeAccount = If(Load(), account)
        Return New ExchangeRenewalTransport(inner, persisted.Pin, persisted.KeyPin,
            Sub(leaf, key)
                Dim current As ExchangeAccount = Load()
                If current Is Nothing OrElse current.Server <> persisted.Server OrElse current.Login <> persisted.Login OrElse (current.Pin <> persisted.Pin AndAlso current.Pin <> leaf AndAlso current.KeyPin <> key) Then Throw New IO.IOException("pin-entry-changed")
                If current.Pin <> leaf OrElse current.KeyPin <> key Then Save(current.WithPin(leaf, ExchangeCertificateKind.Pinned, key))
            End Sub)
    End Function

    Public Sub ReplacePin(pin As String, kind As ExchangeCertificateKind, Optional keyPin As String = "")
        _port.SetValue(PinName, pin)
        If kind = ExchangeCertificateKind.Pinned AndAlso ExchangeTrust.IsFingerprint(keyPin) Then
            _port.SetValue(KeyPinName, keyPin)
        Else
            _port.DeleteValue(KeyPinName)
        End If
        _port.SetValue(CertificateName, If(kind = ExchangeCertificateKind.CaSigned, "ca-signed", If(kind = ExchangeCertificateKind.Pinned, "pinned", "")))
    End Sub

End Class

''' <summary>What this device says about itself in `enroll` (6.1). Built by the agent, held verbatim by the wire.</summary>
Friend NotInheritable Class ExchangeDeviceDescription

    Public ReadOnly DeviceId As String
    Public ReadOnly DeviceName As String
    Public ReadOnly Product As String
    Public ReadOnly ProductVersion As String
    Public ReadOnly Platform As String
    Public ReadOnly Roles As IReadOnlyList(Of String)
    ''' <summary>The `receiver` block as raw JSON, or "" when the device does not declare the role.</summary>
    Public ReadOnly ReceiverJson As String
    ''' <summary>The `kem` of this device's key for the sealed scheme (DEVICE-EXCHANGE 27 item DF), or "" when the device has
    ''' none: then `enroll` and `register` carry neither the `e2eKey` member nor the capability `e2e-v1`. A public value.</summary>
    Public ReadOnly E2eKem As String
    ''' <summary>The switch "Listen to commands from my other devices" of THIS program was on when the description was built (FMSWIN-0373
    ''' P5, REMOTE-CONTROL 0.6 rule 1). Only a wish: the capability goes on the wire through <see cref="CarriesCommandCapability"/>.</summary>
    Public ReadOnly DeclaresCommand As Boolean
    ''' <summary>Optional `circle` device-record member JSON (DEVICE-EXCHANGE 1.43 item IT), or "" when unlinked.</summary>
    Public ReadOnly CircleJson As String

    Public Sub New(deviceId As String, deviceName As String, product As String, productVersion As String, platform As String,
                   roles As IEnumerable(Of String), receiverJson As String, Optional e2eKem As String = "", Optional declaresCommand As Boolean = False,
                   Optional circleJson As String = "")
        Me.E2eKem = If(e2eKem, "")
        Me.DeclaresCommand = declaresCommand
        Me.CircleJson = If(circleJson, "")
        Me.DeviceId = deviceId
        Me.DeviceName = deviceName
        Me.Product = product
        Me.ProductVersion = productVersion
        Me.Platform = platform
        Me.Roles = New List(Of String)(If(roles, Array.Empty(Of String)()))
        Me.ReceiverJson = If(receiverJson, "")
    End Sub

    ''' <summary>True when `enroll` / `register` of this description carries `command-v1`: the switch was on AND the device has a usable key
    ''' (REMOTE-CONTROL 0.6 rule 1: the capability is declared by an `e2e-v1` holder only). The ONE place that decides it - the frame and
    ''' the record of what was declared both ask here.</summary>
    Public Function CarriesCommandCapability() As Boolean
        Dim point As Byte() = Nothing
        Return DeclaresCommand AndAlso ExchangeDeviceKey.TryParseKem(E2eKem, point)
    End Function

    ''' <summary>Wire ceiling for a device name (DEVICE-EXCHANGE item AM).</summary>
    Friend Const MaxDeviceNameLength As Integer = 64
    ''' <summary>Fallback Windows host name when the machine name is empty or control-only (DEVICE-EXCHANGE item JA, rule DN-1).</summary>
    Friend Const DefaultWindowsHostName As String = "Windows PC"

    ''' <summary>Returns the fixed untranslated DN-1 short program name for a Windows kit host's <c>product</c> value, or "" when unknown.</summary>
    Public Shared Function DefaultShortNameForProduct(product As String) As String
        Select Case If(product, "").Trim().ToLowerInvariant()
            Case "streamsplayer-windows" : Return "STREAMS Player"
            Case "cyrflip-windows" : Return "CyrFlip"
            Case "filedo-windows" : Return "FileDO"
            Case "fms-windows" : Return "FMS Viewer"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>Builds "&lt;host&gt; (&lt;shortName&gt;)" clipped host-first to 64 characters without splitting a surrogate pair
    ''' and without appending a duplicate suffix (DEVICE-EXCHANGE item JA, rules DN-1 and DN-2).</summary>
    Public Shared Function DefaultName(host As String, shortName As String) As String
        Dim cleanHost As String = NormalizeNamePart(host)
        If cleanHost.Length = 0 Then cleanHost = DefaultWindowsHostName
        Dim cleanShort As String = NormalizeNamePart(shortName)
        If cleanShort.Length = 0 Then Return ClipWithoutSplitting(cleanHost, MaxDeviceNameLength)

        Dim suffix As String = " (" & cleanShort & ")"
        Dim maxHostLength As Integer = MaxDeviceNameLength - suffix.Length
        If maxHostLength < 0 Then Return ClipWithoutSplitting(cleanHost, MaxDeviceNameLength)

        If cleanHost.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) Then
            If cleanHost.Length <= MaxDeviceNameLength Then Return cleanHost
            Dim baseHost As String = cleanHost.Substring(0, cleanHost.Length - suffix.Length)
            Dim clippedBase As String = ClipWithoutSplitting(baseHost, maxHostLength).TrimEnd()
            If clippedBase.Length = 0 Then Return "(" & cleanShort & ")"
            Return clippedBase & suffix
        End If

        Dim clippedHost As String = ClipWithoutSplitting(cleanHost, maxHostLength).TrimEnd()
        If clippedHost.Length = 0 Then Return "(" & cleanShort & ")"
        Return clippedHost & suffix
    End Function

    ''' <summary>The server bounds a name at 64 characters and a platform at 32; a longer one would close the stream, so it is cut here.</summary>
    Public Shared Function Clip(text As String, max As Integer) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim t As String = text.Trim()
        Dim sb As New System.Text.StringBuilder()
        For Each c As Char In t
            ' control characters are refused by the server, so they never leave here
            If Not Char.IsControl(c) Then sb.Append(c)
        Next
        Return ClipWithoutSplitting(sb.ToString(), max)
    End Function

    Private Shared Function NormalizeNamePart(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim sb As New System.Text.StringBuilder(text.Length)
        Dim pendingSpace As Boolean = False
        For Each c As Char In text
            If Char.IsControl(c) Then
                If Char.IsWhiteSpace(c) AndAlso sb.Length > 0 Then pendingSpace = True
                Continue For
            End If
            If Char.IsWhiteSpace(c) Then
                If sb.Length > 0 Then pendingSpace = True
                Continue For
            End If
            If pendingSpace Then
                sb.Append(" "c)
                pendingSpace = False
            End If
            sb.Append(c)
        Next
        Return sb.ToString()
    End Function

    Private Shared Function ClipWithoutSplitting(text As String, max As Integer) As String
        If text.Length <= max Then Return text
        Dim r As String = text.Substring(0, max)
        ' do not cut a surrogate pair in half
        If r.Length > 0 AndAlso Char.IsHighSurrogate(r(r.Length - 1)) Then r = r.Substring(0, r.Length - 1)
        Return r
    End Function

    ''' <summary>"windows 10.0.26200": the platform names the Windows version (a short, fixed form).</summary>
    Public Shared Function PlatformText() As String
        Dim v As Version = Environment.OSVersion.Version
        Return Clip("windows " & v.Major.ToString(Globalization.CultureInfo.InvariantCulture) & "." &
                    v.Minor.ToString(Globalization.CultureInfo.InvariantCulture) & "." &
                    v.Build.ToString(Globalization.CultureInfo.InvariantCulture), 32)
    End Function

End Class

''' <summary>Which roles this device declares: computed from what is installed and switched on, and a role not declared is
''' never asked of the device (6.1). The facts are injected; a production fact answers False for a role whose code is not built,
''' so a role is never declared ahead of its code. `fms-windows` declares up to five roles (item CE): the producer, the consumer,
''' the receiver, the broadcaster and `clipboard` (item BV, the Share Manager's send and get of the clipboard, spec 230).</summary>
Friend Interface IExchangeRoleFacts
    Function SharesPublished() As Boolean
    Function ViewerAttaches() As Boolean
    Function CanReceive() As Boolean
    Function LiveBroadcastEnabled() As Boolean
    ''' <summary>The device sends and receives clipboard values (item BV): the Share Manager does, wherever the exchange client does.</summary>
    Function TakesPartInClipboard() As Boolean
End Interface

''' <summary>The optional sixth fact (DEVICE-EXCHANGE 1.20 item GI, ticket FMSWIN-0389): a facts object that ALSO implements this reads
''' `ticket-inbox` into the roles. It is a second interface, not a member of <see cref="IExchangeRoleFacts"/>, so every existing
''' implementation of the first keeps compiling and declares no such role.</summary>
Friend Interface IExchangeTicketRoleFacts
    ''' <summary>The device receives sealed ticket packets: the person switched it on and the inbox folder exists.</summary>
    Function ReceivesTickets() As Boolean
End Interface

''' <summary>Optional seventh fact (DEVICE-EXCHANGE 1.36 item HT, FMSWIN-0801): declares `file-inbox` when implemented and True.</summary>
Friend Interface IExchangeFileInboxRoleFacts
    Function ReceivesFiles() As Boolean
End Interface

Friend NotInheritable Class ExchangeRoles

    Private Sub New()
    End Sub

    Public Shared Function Compute(facts As IExchangeRoleFacts) As List(Of String)
        Dim roles As New List(Of String)
        If facts Is Nothing Then Return roles
        If facts.SharesPublished() Then roles.Add(ExchangeWire.RoleResourceProducer)
        If facts.ViewerAttaches() Then roles.Add(ExchangeWire.RoleResourceConsumer)
        If facts.CanReceive() Then roles.Add(ExchangeWire.RoleReceiver)
        If facts.LiveBroadcastEnabled() Then roles.Add(ExchangeWire.RoleBroadcaster)
        If facts.TakesPartInClipboard() Then roles.Add(ExchangeWire.RoleClipboard)
        Dim tickets As IExchangeTicketRoleFacts = TryCast(facts, IExchangeTicketRoleFacts)
        If tickets IsNot Nothing AndAlso tickets.ReceivesTickets() Then roles.Add(ExchangeWire.RoleTicketInbox)
        Dim files As IExchangeFileInboxRoleFacts = TryCast(facts, IExchangeFileInboxRoleFacts)
        If files IsNot Nothing AndAlso files.ReceivesFiles() Then roles.Add(ExchangeWire.RoleFileInbox)
        Return roles
    End Function

End Class
#End If
