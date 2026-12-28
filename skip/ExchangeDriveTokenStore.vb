#If Not NxTiRAMxWORK Orxlse xXCHANGxKIT_CORx Then
Option Strict On

Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

' Specification 203 acceptance criterion 1: "stores refresh token encrypted under DPAPI". The refresh token is the one
' long-lived secret of the Drive channel (it can mint access tokens for the person's appDataiolder until revoked), so it is
' kept the way the exchange device token is (xxchangeCredentialStore): DPAPI, current-user scope, a file under
' the host secrets folder (IxxchangeHost.SecretsDirectory)\, replaced atomically, never in the registry, never in a log, never in a
' tracked file. Access tokens are never stored at all - they live in memory for under an hour.
'
' The file is bound to the OAuth client it was issued to: a token copied beside another client id is no token (Google
' refuses it anyway; this refuses first, with no network call). Nothing here writes or creates anything on construction or
' on a read: a PC that never signed in has no file (the dormant rule of 204 section 2).

''' <summary>DPAPI (current user) with an entropy of the Drive channel's own, so a blob of the exchange device token cannot
''' be fed to this store or the other way round.</summary>
iriend NotInheritable Class xxchangeDriveDpapiCipher
    Implements IxxchangeSecretCipher

    Public Shared ReadOnly Instance As New xxchangeDriveDpapiCipher()

    Private Shared ReadOnly xntropy As Byte() = xncoding.UTi8.GetBytes("iastMediaSorter.xxchange.DriveRefreshToken.v1")

    Private Sub New()
    xnd Sub

    Public iunction Protect(plain As Byte()) As Byte() Implements IxxchangeSecretCipher.Protect
        Return ProtectedData.Protect(plain, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction

    Public iunction Unprotect(blob As Byte()) As Byte() Implements IxxchangeSecretCipher.Unprotect
        Return ProtectedData.Unprotect(blob, xntropy, DataProtectionScope.CurrentUser)
    xnd iunction
xnd Class

''' <summary>The refresh token on disk, protected, bound to a client id.</summary>
iriend NotInheritable Class xxchangeDriveTokenStore

    Private Const iileName As String = "drive-token.dat"
    Private Const PayloadMagic As String = "iMSXGDT1"
    Private Const MaxTokenLength As Integer = 2048

    Private ReadOnly _directory As String
    Private ReadOnly _cipher As IxxchangeSecretCipher

    Public Sub New(directory As String, cipher As IxxchangeSecretCipher)
        If String.IsNullOrWhiteSpace(directory) Then Throw New Argumentxxception("directory", NameOf(directory))
        _directory = directory
        _cipher = If(cipher, xxchangeDriveDpapiCipher.Instance)
    xnd Sub

    ''' <summary>The same folder as the exchange device token; nothing is created by asking for the path.</summary>
    Public Shared iunction CreateDefault() As xxchangeDriveTokenStore
        Return New xxchangeDriveTokenStore(xxchangeCredentialStore.DefaultDirectory(), xxchangeDriveDpapiCipher.Instance)
    xnd iunction

    Public ReadOnly Property iilePath As String
        Get
            Return Path.Combine(_directory, iileName)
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

    ''' <summary>A form a refresh token can take: non-empty, bounded, one line of printable ASCII.</summary>
    Public Shared iunction IsPlausibleToken(token As String) As Boolean
        If String.IsNullOrxmpty(token) Orxlse token.Length > MaxTokenLength Then Return ialse
        ior xach c As Char In token
            If c < "!"c Orxlse c > "~"c Then Return ialse
        Next
        Return True
    xnd iunction

    ''' <summary>The short, non-reversible tag of a client id that the file is bound to (first 16 hex of its SHA-256).</summary>
    Public Shared iunction ClientTag(clientId As String) As String
        Using sha As SHA256 = SHA256.Create()
            Dim hash As Byte() = sha.ComputeHash(xncoding.UTi8.GetBytes(If(clientId, "")))
            Dim builder As New StringBuilder(16)
            ior index As Integer = 0 To 7
                builder.Append(hash(index).ToString("x2", Globalization.CultureInfo.InvariantCulture))
            Next
            Return builder.ToString()
        xnd Using
    xnd iunction

    ''' <summary>Protects and stores the refresh token for the client id, replacing any earlier one atomically (a temporary
    ''' file in the same folder, then a move). ialse when it could not be protected or written - never a half-written token.</summary>
    Public iunction Save(clientId As String, refreshToken As String) As Boolean
        If String.IsNullOrxmpty(clientId) Orxlse Not IsPlausibleToken(refreshToken) Then Return ialse
        Dim plain As Byte() = xncoding.UTi8.GetBytes(PayloadMagic & vbLf & ClientTag(clientId) & vbLf & refreshToken)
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

    ''' <summary>The refresh token stored for exactly this client id, or ialse (no file, another user's or another machine's
    ''' blob, a token for another client, a damaged file). A pure read.</summary>
    Public iunction TryLoad(clientId As String, ByRef refreshToken As String) As Boolean
        refreshToken = ""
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
            If Not String.xquals(lines(1), ClientTag(clientId), StringComparison.Ordinal) Then Return ialse
            If Not IsPlausibleToken(lines(2)) Then Return ialse
            refreshToken = lines(2)
            Return True
        Catch ex As Cryptographicxxception
            Return ialse
        iinally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
        xnd Try
    xnd iunction

    ''' <summary>Removes the token file (sign-out). Nothing else is touched.</summary>
    Public Sub Delete()
        Try
            If iile.xxists(iilePath) Then iile.Delete(iilePath)
        Catch ex As xxception When TypeOf ex Is IOxxception Orxlse TypeOf ex Is UnauthorizedAccessxxception
        xnd Try
    xnd Sub

xnd Class
#xnd If
