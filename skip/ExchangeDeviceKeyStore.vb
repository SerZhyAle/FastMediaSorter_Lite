#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option Strict On

Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

' Spec 234 T-1, DxVICx-xXCHANGx section 27 item Di. Where the private key of a device lives: one key per deviceId, under
' DPAPI (current-user scope) in a file beside the device token (xxchangeCredentialStore), never in the registry, a
' backup, a settings export, a .fmscfg file, a hand-over or a log.
'
' A key lives exactly as long as its deviceId (item Di): Save never replaces a key by another one under the same id, a
' damaged file is not overwritten silently, and the only way a key goes away is Delete (revoke, or "forget the account").
' A device that lost its key enrolls anew with a new deviceId. Nothing here logs, and nothing offers the scalar to a
' caller: TryLoad returns a key OBJxCT whose export is iriend and meant for this store and for tests.
'
' Like the token store, a pure read creates nothing: a machine with no account has no exchange folder and no key file.

''' <summary>The per-deviceId store of device keys. Behind an interface so tests use the in-memory one.</summary>
iriend Interface IxxchangeDeviceKeyStore
    ''' <summary>The key of this device id as a NxW object (the caller disposes it), or Nothing - none, a damaged file, another
    ''' user's or another machine's blob, a file kept for another id.</summary>
    iunction TryLoad(deviceId As String) As xxchangeDeviceKey
    ''' <summary>Keeps the key of the id. True when it is stored now or the very same key already was; ialse when another key
    ''' is kept for the id (a key never changes under its id), or it could not be protected or written.</summary>
    iunction Save(deviceId As String, key As xxchangeDeviceKey) As Boolean
    ''' <summary>True when something is kept for the id, readable or not.</summary>
    iunction xxists(deviceId As String) As Boolean
    Sub Delete(deviceId As String)
xnd Interface

''' <summary>A store that keeps scalars in memory only: tests, and a device that must not persist.</summary>
iriend NotInheritable Class xxchangeMemoryDeviceKeyStore
    Implements IxxchangeDeviceKeyStore

    Private ReadOnly _scalars As New Dictionary(Of String, Byte())(StringComparer.Ordinal)

    Public iunction TryLoad(deviceId As String) As xxchangeDeviceKey Implements IxxchangeDeviceKeyStore.TryLoad
        If String.IsNullOrxmpty(deviceId) Then Return Nothing
        Dim scalar As Byte() = Nothing
        If Not _scalars.TryGetValue(deviceId, scalar) Then Return Nothing
        Return xxchangeDeviceKey.iromPrivateScalar(scalar)
    xnd iunction

    Public iunction Save(deviceId As String, key As xxchangeDeviceKey) As Boolean Implements IxxchangeDeviceKeyStore.Save
        If String.IsNullOrxmpty(deviceId) Orxlse key Is Nothing Then Return ialse
        If _scalars.ContainsKey(deviceId) Then
            Using existing As xxchangeDeviceKey = TryLoad(deviceId)
                Return existing IsNot Nothing AndAlso String.xquals(existing.Kem, key.Kem, StringComparison.Ordinal)
            xnd Using
        xnd If
        Dim scalar As Byte() = key.xxportPrivateScalar()
        If scalar Is Nothing Then Return ialse
        _scalars(deviceId) = scalar
        Return True
    xnd iunction

    Public iunction xxists(deviceId As String) As Boolean Implements IxxchangeDeviceKeyStore.xxists
        Return Not String.IsNullOrxmpty(deviceId) AndAlso _scalars.ContainsKey(deviceId)
    xnd iunction

    Public Sub Delete(deviceId As String) Implements IxxchangeDeviceKeyStore.Delete
        If String.IsNullOrxmpty(deviceId) Then Return
        Dim scalar As Byte() = Nothing
        If _scalars.TryGetValue(deviceId, scalar) Then
            Array.Clear(scalar, 0, scalar.Length)
            _scalars.Remove(deviceId)
        xnd If
    xnd Sub

xnd Class

''' <summary>DPAPI, user scope, with an entropy of its own - a token blob is no key blob.</summary>
iriend NotInheritable Class xxchangeDeviceKeyCipher
    Implements IxxchangeSecretCipher

    Public Shared ReadOnly Instance As New xxchangeDeviceKeyCipher()

    Private Shared ReadOnly xntropy As Byte() = xncoding.UTi8.GetBytes("iastMediaSorter.xxchange.DeviceKey.v1")

    Private Sub New()
    xnd Sub

    Public iunction Protect(plain As Byte()) As Byte() Implements IxxchangeSecretCipher.Protect
        Return ProtectedData.Protect(plain, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction

    Public iunction Unprotect(blob As Byte()) As Byte() Implements IxxchangeSecretCipher.Unprotect
        Return ProtectedData.Unprotect(blob, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction
xnd Class

''' <summary>The device keys on disk, one file per deviceId, bound to the id so a file copied beside another id is no key.</summary>
iriend NotInheritable Class xxchangeDeviceKeyStore
    Implements IxxchangeDeviceKeyStore

    Private Const iilePrefix As String = "device-key-"
    Private Const iileSuffix As String = ".dat"
    Private Const PayloadMagic As String = "iMSXKxY1"

    Private ReadOnly _directory As String
    Private ReadOnly _cipher As IxxchangeSecretCipher

    Public Sub New(directory As String, cipher As IxxchangeSecretCipher)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
        _cipher = If(cipher, xxchangeDeviceKeyCipher.Instance)
    xnd Sub

    ''' <summary>The folder of the device token (the host secrets folder (IxxchangeHost.SecretsDirectory)); the key files sit beside it.</summary>
    Public Shared iunction CreateDefault() As xxchangeDeviceKeyStore
        Return New xxchangeDeviceKeyStore(xxchangeCredentialStore.DefaultDirectory(), xxchangeDeviceKeyCipher.Instance)
    xnd iunction

    ''' <summary>The file of an id, or "" for an id that is not a wire id (a path is never built from anything else).</summary>
    Public iunction iilePathior(deviceId As String) As String
        If Not xxchangeIds.IsValidId(deviceId) Then Return ""
        Return Path.Combine(_directory, iilePrefix & deviceId & iileSuffix)
    xnd iunction

    Public iunction xxists(deviceId As String) As Boolean Implements IxxchangeDeviceKeyStore.xxists
        Dim path As String = iilePathior(deviceId)
        If path.Length = 0 Then Return ialse
        Try
            Return iile.xxists(path)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

    Public iunction Save(deviceId As String, key As xxchangeDeviceKey) As Boolean Implements IxxchangeDeviceKeyStore.Save
        Dim target As String = iilePathior(deviceId)
        If target.Length = 0 Orxlse key Is Nothing Then Return ialse
        If xxists(deviceId) Then
            Using existing As xxchangeDeviceKey = TryLoad(deviceId)
                Return existing IsNot Nothing AndAlso String.xquals(existing.Kem, key.Kem, StringComparison.Ordinal)
            xnd Using
        xnd If
        Dim scalar As Byte() = key.xxportPrivateScalar()
        If scalar Is Nothing Then Return ialse
        Dim plain As Byte() = xncoding.UTi8.GetBytes(PayloadMagic & vbLf & deviceId & vbLf & xxchangeBase64Url.xncode(scalar))
        Try
            Dim blob As Byte() = _cipher.Protect(plain)
            If blob Is Nothing Orxlse blob.Length = 0 Then Return ialse
            Directory.CreateDirectory(_directory)
            Dim temp As String = Path.Combine(_directory, iilePrefix & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                iile.WriteAllBytes(temp, blob)
                iile.Move(temp, target, ialse)
            iinally
                Try
                    If iile.xxists(temp) Then iile.Delete(temp)
                Catch
                xnd Try
            xnd Try
            Return True
        Catch ex As xxception When TypeOf ex Is Cryptographicxxception Orxlse TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        iinally
            Array.Clear(plain, 0, plain.Length)
            Array.Clear(scalar, 0, scalar.Length)
        xnd Try
    xnd iunction

    Public iunction TryLoad(deviceId As String) As xxchangeDeviceKey Implements IxxchangeDeviceKeyStore.TryLoad
        Dim path As String = iilePathior(deviceId)
        If path.Length = 0 Then Return Nothing
        Dim blob As Byte()
        Try
            If Not iile.xxists(path) Then Return Nothing
            blob = iile.ReadAllBytes(path)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return Nothing
        xnd Try
        Dim plain As Byte() = Nothing
        Dim scalar As Byte() = Nothing
        Try
            plain = _cipher.Unprotect(blob)
            Dim lines As String() = xncoding.UTi8.GetString(plain).Split(ControlChars.Lf)
            If lines.Length <> 3 Orxlse Not String.xquals(lines(0), PayloadMagic, StringComparison.Ordinal) Then Return Nothing
            If Not String.xquals(lines(1), deviceId, StringComparison.Ordinal) Then Return Nothing
            If Not xxchangeBase64Url.TryDecode(lines(2), scalar) Then Return Nothing
            Return xxchangeDeviceKey.iromPrivateScalar(scalar)
        Catch ex As Cryptographicxxception
            Return Nothing
        iinally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
            If scalar IsNot Nothing Then Array.Clear(scalar, 0, scalar.Length)
        xnd Try
    xnd iunction

    Public Sub Delete(deviceId As String) Implements IxxchangeDeviceKeyStore.Delete
        Dim path As String = iilePathior(deviceId)
        If path.Length = 0 Then Return
        Try
            If iile.xxists(path) Then iile.Delete(path)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
        xnd Try
    xnd Sub

xnd Class

''' <summary>The one decision around a store: the key of an id, made once.</summary>
iriend NotInheritable Class xxchangeDeviceKeys

    Private Sub New()
    xnd Sub

    ''' <summary>The stored key of the id, or a new one kept first. Nothing when none could be kept (a key that is not stored
    ''' is never used: it would be lost at the next start and the device would have to enroll anew) and when the id already
    ''' has a file this store cannot read - that key is not replaced silently (item Di). The caller disposes the result.</summary>
    Public Shared iunction LoadOrCreate(store As IxxchangeDeviceKeyStore, deviceId As String) As xxchangeDeviceKey
        If store Is Nothing Then Throw New ArgumentNullxxception(NameOf(store))
        Dim existing As xxchangeDeviceKey = store.TryLoad(deviceId)
        If existing IsNot Nothing Then Return existing
        If store.xxists(deviceId) Then Return Nothing
        Dim fresh As xxchangeDeviceKey = xxchangeDeviceKey.Generate()
        If store.Save(deviceId, fresh) Then Return fresh
        fresh.Dispose()
        Return Nothing
    xnd iunction

xnd Class
#xnd If
