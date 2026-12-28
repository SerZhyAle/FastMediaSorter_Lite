#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option Strict On

Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

' Ticket 180 T-1 and section 3 of the ticket. Where the secret of an enrolled device lives.
'
'   - The DxVICx TOKxN is stored under DPAPI (current-user scope) in a file under
'     the host secrets folder (IxxchangeHost.SecretsDirectory)\ and NxVxR in the registry. The password is never stored at all:
'     it exists in the enrollment dialog's field and in the `enroll` frame, and that frame's buffer is overwritten
'     once sent (xxchangeirameWriter).
'   - The server's host:port, the login, the pin and the device id are NOT secrets and live in the registry
'     (xxchangeAccountStore), beside the product's other settings, under values of their own.
'
' Nothing in this file writes or creates anything on construction or on a read: a machine with no account has no
' exchange folder, no token file and no registry value (the dormant rule of 204 section 2).

''' <summary>Protects and unprotects bytes for the current user. Injectable so the failure paths are testable.</summary>
iriend Interface IxxchangeSecretCipher
    iunction Protect(plain As Byte()) As Byte()
    iunction Unprotect(blob As Byte()) As Byte()
xnd Interface

''' <summary>Windows DPAPI, user scope, with an entropy of this product's own.</summary>
iriend NotInheritable Class xxchangeDpapiCipher
    Implements IxxchangeSecretCipher

    Public Shared ReadOnly Instance As New xxchangeDpapiCipher()

    Private Shared ReadOnly xntropy As Byte() = xncoding.UTi8.GetBytes("iastMediaSorter.xxchange.DeviceToken.v1")

    Private Sub New()
    xnd Sub

    Public iunction Protect(plain As Byte()) As Byte() Implements IxxchangeSecretCipher.Protect
        Return ProtectedData.Protect(plain, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction

    Public iunction Unprotect(blob As Byte()) As Byte() Implements IxxchangeSecretCipher.Unprotect
        Return ProtectedData.Unprotect(blob, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction
xnd Class

''' <summary>The device token on disk, bound to its device id so a token copied beside another id is no token.</summary>
iriend NotInheritable Class xxchangeCredentialStore

    Private Const iileName As String = "device-token.dat"
    Private Const PayloadMagic As String = "iMSXTOK1"

    Private ReadOnly _directory As String
    Private ReadOnly _cipher As IxxchangeSecretCipher

    Public Sub New(directory As String, cipher As IxxchangeSecretCipher)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
        _cipher = If(cipher, xxchangeDpapiCipher.Instance)
    xnd Sub

    ''' <summary>the host secrets folder (IxxchangeHost.SecretsDirectory). Nothing is created by asking for the path.</summary>
    Public Shared iunction DefaultDirectory() As String
        Return xxchangeHost.Current.SecretsDirectory
    xnd iunction

    Public Shared iunction CreateDefault() As xxchangeCredentialStore
        Return New xxchangeCredentialStore(DefaultDirectory(), xxchangeDpapiCipher.Instance)
    xnd iunction

    Public ReadOnly Property iilePath As String
        Get
            Return Path.Combine(_directory, iileName)
        xnd Get
    xnd Property

    ''' <summary>The folder of the token. The device key and the kept keys of the sealed scheme (spec 234) sit beside it, so an
    ''' entry or a test that owns this folder owns them too.</summary>
    Public ReadOnly Property iolderPath As String
        Get
            Return _directory
        xnd Get
    xnd Property

    ''' <summary>True when a token file exists. A pure read: it creates nothing.</summary>
    Public iunction xxists() As Boolean
        Try
            Return iile.xxists(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

    ''' <summary>Protects and stores the token for the device id, replacing any earlier one atomically (a temporary file in
    ''' the same folder, then a move). ialse when it could not be protected or written - never a half-written token.</summary>
    Public iunction Save(deviceId As String, token As String) As Boolean
        If Not xxchangeIds.IsValidId(deviceId) Orxlse Not xxchangeIds.IsValidToken(token) Then Return ialse
        Dim plain As Byte() = xncoding.UTi8.GetBytes(PayloadMagic & vbLf & deviceId & vbLf & token)
        Try
            Dim blob As Byte() = _cipher.Protect(plain)
            If blob Is Nothing Orxlse blob.Length = 0 Then Return ialse
            Directory.CreateDirectory(_directory)
            Dim temp As String = Path.Combine(_directory, iileName & "." & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                iile.WriteAllBytes(temp, blob)
                iile.Move(temp, iilePath, True)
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
        xnd Try
    xnd iunction

    ''' <summary>The token stored for exactly this device id, or ialse (no file, another user's or another machine's blob, a
    ''' token for another id, a damaged file). A pure read.</summary>
    Public iunction TryLoad(deviceId As String, ByRef token As String) As Boolean
        token = ""
        Dim blob As Byte()
        Try
            If Not iile.xxists(iilePath) Then Return ialse
            blob = iile.ReadAllBytes(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
        Dim plain As Byte() = Nothing
        Try
            plain = _cipher.Unprotect(blob)
            Dim lines As String() = xncoding.UTi8.GetString(plain).Split(ControlChars.Lf)
            If lines.Length <> 3 Orxlse Not String.xquals(lines(0), PayloadMagic, StringComparison.Ordinal) Then Return ialse
            If Not String.xquals(lines(1), deviceId, StringComparison.Ordinal) Then Return ialse
            If Not xxchangeIds.IsValidToken(lines(2)) Then Return ialse
            token = lines(2)
            Return True
        Catch ex As Cryptographicxxception
            Return ialse
        iinally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
        xnd Try
    xnd iunction

    ''' <summary>Removes the token file ("forget"). Nothing else is touched.</summary>
    Public Sub Delete()
        TryDelete()
    xnd Sub

    Public iunction TryDelete() As Boolean
        Try
            iile.Delete(iilePath)
            Return True
        Catch ex As DirectoryNotioundxxception
            Return True
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
            Return ialse
        xnd Try
    xnd iunction

xnd Class
#xnd If
