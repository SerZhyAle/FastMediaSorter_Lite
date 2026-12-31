#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Security.AccessControl
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text

' DEVICE-EXCHANGE 1.43 section 67 item IU (PERSONAL-ACCESS-CIRCLE-2026-12-26.md section 4.1).
' Pure FMSLINK1: codec and .fmslink reader/writer, with single-use zero-erasable linkSecret holder.
' Zero UI strings, zero System.Drawing, zero ZXing.Net, zero logging, zero product references.

Friend Enum ExchangeLinkTransport
    Server = 0
    Drive = 1
End Enum

Friend NotInheritable Class ExchangeLinkStringReason

    Private Sub New()
    End Sub

    Public Const None As String = ""
    Public Const NotALink As String = "not-a-link"
    Public Const FormatUnsupported As String = "format-unsupported"
    Public Const TooLong As String = "too-long"
    Public Const Whitespace As String = "whitespace"
    Public Const NotAscii As String = "not-ascii"
    Public Const BadEscape As String = "bad-escape"
    Public Const BadUtf8 As String = "bad-utf8"
    Public Const MalformedField As String = "malformed-field"
    Public Const RepeatedKey As String = "repeated-key"
    Public Const BadTransport As String = "bad-t"
    Public Const MissingField As String = "missing-field"
    Public Const BadEndpoint As String = "bad-x"
    Public Const BadFingerprint As String = "bad-fp"
    Public Const BadLogin As String = "bad-u"
    Public Const BadPairingCode As String = "bad-c"
    Public Const BadLinkId As String = "bad-lid"
    Public Const BadLinkSecret As String = "bad-ls"
    Public Const BadInviter As String = "bad-inv"
    Public Const BadInviterKeyHash As String = "bad-ik"
    Public Const BadExpiry As String = "bad-exp"
    Public Const FileTooLong As String = "file-too-long"
    Public Const FileLines As String = "file-lines"
    Public Const FileIoError As String = "file-io-error"
    Public Const ParentMissing As String = "parent-missing"
    Public Const FileExists As String = "file-exists"

End Class

''' <summary>Parsed FMSLINK1: payload carrying the single-use secret holder. Dispose when done.</summary>
Friend NotInheritable Class ExchangeLinkStringValue
    Implements IDisposable

    Public ReadOnly Transport As ExchangeLinkTransport
    Public ReadOnly Endpoint As String
    Public ReadOnly Fingerprint As String
    Public ReadOnly Login As String
    Public ReadOnly PairingCode As String
    Public ReadOnly LinkId As String
    Public ReadOnly LinkSecret As ExchangeCircleSecretHolder
    Public ReadOnly InviterDeviceId As String
    Public ReadOnly InviterKeySha256 As String
    Public ReadOnly ExpiresAtUnix As Long

    Public Sub New(transport As ExchangeLinkTransport, endpoint As String, fingerprint As String,
                   login As String, pairingCode As String, linkId As String,
                   linkSecret As ExchangeCircleSecretHolder, inviterDeviceId As String,
                   inviterKeySha256 As String, expiresAtUnix As Long)
        Me.Transport = transport
        Me.Endpoint = If(endpoint, "")
        Me.Fingerprint = If(fingerprint, "")
        Me.Login = If(login, "")
        Me.PairingCode = If(pairingCode, "")
        Me.LinkId = If(linkId, "")
        Me.LinkSecret = linkSecret
        Me.InviterDeviceId = If(inviterDeviceId, "")
        Me.InviterKeySha256 = If(inviterKeySha256, "")
        Me.ExpiresAtUnix = expiresAtUnix
    End Sub

    Public Function IsExpired(nowUnix As Long) As Boolean
        Return nowUnix > ExpiresAtUnix
    End Function

    Public Sub Wipe()
        If LinkSecret IsNot Nothing Then LinkSecret.Erase()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Wipe()
    End Sub

    ''' <summary>Type name only: a FMSLINK1 payload is a secret until consumed or expired.</summary>
    Public Overrides Function ToString() As String
        Return "ExchangeLinkStringValue"
    End Function

End Class

Friend NotInheritable Class ExchangeLinkStringResult

    Public ReadOnly Value As ExchangeLinkStringValue
    Public ReadOnly Reason As String
    Public ReadOnly Detail As String

    Private Sub New(value As ExchangeLinkStringValue, reason As String, detail As String)
        Me.Value = value
        Me.Reason = reason
        Me.Detail = detail
    End Sub

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return Value IsNot Nothing
        End Get
    End Property

    Friend Shared Function Ok(value As ExchangeLinkStringValue) As ExchangeLinkStringResult
        Return New ExchangeLinkStringResult(value, ExchangeLinkStringReason.None, "")
    End Function

    Friend Shared Function Refused(reason As String, detail As String) As ExchangeLinkStringResult
        Return New ExchangeLinkStringResult(Nothing, reason, detail)
    End Function

    Public Overrides Function ToString() As String
        Return If(Succeeded, "Ok", Reason)
    End Function

End Class

Friend NotInheritable Class ExchangeLinkString

    Public Const Prefix As String = "FMSLINK1:"
    Public Const MaxText As Integer = 512
    Public Const MaxFileBytes As Integer = 4096
    Public Const FileExtension As String = ".fmslink"
    Public Const MediaType As String = "application/x-fmslink"

    Private Const CrockfordAlphabet As String = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"
    Private Const PairingCodeLength As Integer = 8

    Private Shared ReadOnly StrictUtf8 As New UTF8Encoding(False, True)
    Private Shared ReadOnly KnownKeys As New HashSet(Of String)(StringComparer.Ordinal) From {
        "t", "x", "fp", "u", "c", "lid", "ls", "inv", "ik", "exp"
    }

    Private Sub New()
    End Sub

    Public Shared Function IsValidPairingCode(code As String) As Boolean
        If code Is Nothing OrElse code.Length <> PairingCodeLength Then Return False
        For Each c As Char In code
            If CrockfordAlphabet.IndexOf(c) < 0 Then Return False
        Next
        Return True
    End Function

    ' ---------------------------------------------------------------- reading

    Public Shared Function Parse(text As String) As ExchangeLinkStringResult
        Dim s As String = If(text, "")
        If s.Length > 0 AndAlso s(0) = ChrW(&HFEFF) Then s = s.Substring(1)
        Return ParseText(s)
    End Function

    ' The reading after the one leading byte-order mark is gone: Parse and ParseFile each drop it once, and a second one
    ' is not a prefix (PERSONAL-ACCESS-CIRCLE 4.1).
    Private Shared Function ParseText(text As String) As ExchangeLinkStringResult
        Dim s As String = text.Trim()

        If IsNewerMajorPrefix(s) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FormatUnsupported, "unsupported FMSLINK version")
        End If
        If Not s.StartsWith(Prefix, StringComparison.Ordinal) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.NotALink, "missing FMSLINK1: prefix")
        End If
        If ScalarCount(s) > MaxText Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.TooLong, "more than 512 characters")
        End If
        For Each ch As Char In s
            If Char.IsWhiteSpace(ch) Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.Whitespace, "internal whitespace")
            End If
            If AscW(ch) < &H21 OrElse AscW(ch) > &H7E Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.NotAscii, "non-ASCII or control character")
            End If
        Next

        Dim body As String = s.Substring(Prefix.Length)
        If body.Length = 0 Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MissingField, "no fields")
        End If

        Dim values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each field As String In body.Split("&"c)
            If field.Length = 0 Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MalformedField, "empty field")
            End If
            Dim eq As Integer = field.IndexOf("="c)
            If eq <= 0 Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MalformedField, "missing key or =")
            End If
            Dim key As String = field.Substring(0, eq)
            If KnownKeys.Contains(key) Then
                If values.ContainsKey(key) Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.RepeatedKey, key & " repeated")
                End If
                Dim decoded As String = Nothing
                Dim err As ExchangeLinkStringResult = Unescape(field.Substring(eq + 1), decoded)
                If err IsNot Nothing Then Return err
                If decoded.Length = 0 Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MalformedField, key & " empty")
                End If
                values(key) = decoded
            End If
        Next

        ' Transport hint `t`: absent means server, "drive" means Drive-only.
        Dim transport As ExchangeLinkTransport = ExchangeLinkTransport.Server
        Dim tVal As String = Nothing
        If values.TryGetValue("t", tVal) Then
            Select Case tVal
                Case "server" : transport = ExchangeLinkTransport.Server
                Case "drive" : transport = ExchangeLinkTransport.Drive
                Case Else
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadTransport, "unknown transport")
            End Select
        End If

        ' Required fields for all transports.
        Dim lid As String = Nothing
        Dim ls As String = Nothing
        Dim inv As String = Nothing
        Dim ik As String = Nothing
        Dim expText As String = Nothing
        If Not values.TryGetValue("lid", lid) OrElse
           Not values.TryGetValue("ls", ls) OrElse
           Not values.TryGetValue("inv", inv) OrElse
           Not values.TryGetValue("ik", ik) OrElse
           Not values.TryGetValue("exp", expText) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MissingField, "missing required link field")
        End If

        Dim lidRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(lid, ExchangeCircleConstants.LinkIdBytes, lidRaw) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLinkId, "lid must be 22-char base64url")
        End If
        Dim lsRaw As Byte() = Nothing
        If Not ExchangeCircleCrypto.TryDecodeBase64Url(ls, ExchangeCircleConstants.LinkSecretBytes, lsRaw) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLinkSecret, "ls must be 43-char base64url")
        End If
        Try
            If Not ExchangeIds.IsValidId(inv) Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadInviter, "inv must be 22-char base64url")
            End If
            Dim ikRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(ik, ExchangeCircleConstants.HashBytes, ikRaw) Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadInviterKeyHash, "ik must be 43-char base64url")
            End If
            Dim expUnix As Long = 0L
            If Not TryParsePositiveUnix(expText, expUnix) Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadExpiry, "exp must be positive decimal Unix seconds")
            End If

            Dim endpoint As String = ""
            Dim fp As String = ""
            Dim login As String = ""
            Dim pairingCode As String = ""

            If transport = ExchangeLinkTransport.Server Then
                Dim xRaw As String = Nothing
                Dim uRaw As String = Nothing
                Dim cRaw As String = Nothing
                If Not values.TryGetValue("x", xRaw) OrElse Not values.TryGetValue("u", uRaw) OrElse Not values.TryGetValue("c", cRaw) Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MissingField, "server link requires x, u, and c")
                End If
                Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(xRaw, "", "", uRaw)
                If Not built.Succeeded Then
                    Dim r As String = If(built.Reason = ExchangeConnectionStringReason.BadLogin, ExchangeLinkStringReason.BadLogin, ExchangeLinkStringReason.BadEndpoint)
                    Return ExchangeLinkStringResult.Refused(r, built.Detail)
                End If
                endpoint = built.Value.Endpoint
                login = built.Value.Login
                If Not IsValidPairingCode(cRaw) Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadPairingCode, "c must be 8 Crockford base32 characters")
                End If
                pairingCode = cRaw
            Else
                Dim xOpt As String = Nothing
                If values.TryGetValue("x", xOpt) Then
                    Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(xOpt, "", "", "")
                    If Not built.Succeeded Then Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadEndpoint, built.Detail)
                    endpoint = built.Value.Endpoint
                End If
                Dim uOpt As String = Nothing
                If values.TryGetValue("u", uOpt) Then
                    Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("example.test:443", "", "", uOpt)
                    If Not built.Succeeded Then Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLogin, built.Detail)
                    login = built.Value.Login
                End If
                Dim cOpt As String = Nothing
                If values.TryGetValue("c", cOpt) Then
                    If Not IsValidPairingCode(cOpt) Then Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadPairingCode, "c invalid")
                    pairingCode = cOpt
                End If
            End If

            Dim fpRaw As String = Nothing
            If values.TryGetValue("fp", fpRaw) Then
                If Not ExchangeConnectionString.IsCanonicalFingerprint(fpRaw) Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadFingerprint, "fp must be SHA256:<43 canonical base64>")
                End If
                fp = fpRaw
            End If

            Dim holder As ExchangeCircleSecretHolder = ExchangeCircleSecretHolder.FromBytes(lsRaw)
            Return ExchangeLinkStringResult.Ok(New ExchangeLinkStringValue(transport, endpoint, fp, login, pairingCode, lid, holder, inv, ik, expUnix))
        Finally
            CryptographicOperations.ZeroMemory(lsRaw)
        End Try
    End Function

    Public Shared Function ParseFile(bytes As Byte()) As ExchangeLinkStringResult
        If bytes Is Nothing Then bytes = Array.Empty(Of Byte)()
        If bytes.Length > MaxFileBytes Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileTooLong, "more than 4096 bytes")
        End If
        Dim s As String
        Try
            s = StrictUtf8.GetString(bytes)
        Catch ex As ArgumentException
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadUtf8, "file is not valid UTF-8")
        End Try
        If s.Length > 0 AndAlso s(0) = ChrW(&HFEFF) Then s = s.Substring(1)
        Dim content As String = ""
        For Each line As String In s.Split({ChrW(10), ChrW(13)}, StringSplitOptions.RemoveEmptyEntries)
            If line.Trim().Length = 0 Then Continue For
            If content.Length > 0 Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileLines, "more than one non-empty line")
            End If
            content = line
        Next
        Return ParseText(content)
    End Function

    Public Shared Function TryReadFile(path As String) As ExchangeLinkStringResult
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "file not found")
        End If
        Dim buffer(MaxFileBytes) As Byte
        Dim total As Integer = 0
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                While total < buffer.Length
                    Dim read As Integer = fs.Read(buffer, total, buffer.Length - total)
                    If read = 0 Then Exit While
                    total += read
                End While
            End Using
            If total > MaxFileBytes Then
                Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileTooLong, "more than 4096 bytes")
            End If
            Dim exact(total - 1) As Byte
            System.Buffer.BlockCopy(buffer, 0, exact, 0, total)
            Try
                Return ParseFile(exact)
            Finally
                CryptographicOperations.ZeroMemory(exact)
            End Try
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "could not read file")
        Finally
            CryptographicOperations.ZeroMemory(buffer)
        End Try
    End Function

    ' ---------------------------------------------------------------- writing

    ''' <summary>Formats canonical FMSLINK1: in writer key order: t, x, fp, u, c, lid, ls, inv, ik, exp.</summary>
    Public Shared Function Format(value As ExchangeLinkStringValue, ByRef refusal As ExchangeLinkStringResult) As String
        refusal = Nothing
        If value Is Nothing Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.MissingField, "no value")
            Return Nothing
        End If
        Dim secretRaw As Byte() = If(value.LinkSecret Is Nothing, Nothing, value.LinkSecret.CopyBytes())
        If secretRaw Is Nothing OrElse secretRaw.Length <> ExchangeCircleConstants.LinkSecretBytes Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLinkSecret, "link secret missing or erased")
            Return Nothing
        End If
        Try
            Dim lidRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(value.LinkId, ExchangeCircleConstants.LinkIdBytes, lidRaw) Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLinkId, "lid invalid")
                Return Nothing
            End If
            If Not ExchangeIds.IsValidId(value.InviterDeviceId) Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadInviter, "inv invalid")
                Return Nothing
            End If
            Dim ikRaw As Byte() = Nothing
            If Not ExchangeCircleCrypto.TryDecodeBase64Url(value.InviterKeySha256, ExchangeCircleConstants.HashBytes, ikRaw) Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadInviterKeyHash, "ik invalid")
                Return Nothing
            End If
            If value.ExpiresAtUnix <= 0L Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadExpiry, "exp must be positive")
                Return Nothing
            End If

            Dim endpoint As String = ""
            Dim login As String = ""
            If value.Transport = ExchangeLinkTransport.Server Then
                Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(value.Endpoint, "", "", value.Login)
                If Not built.Succeeded Then
                    Dim r As String = If(built.Reason = ExchangeConnectionStringReason.BadLogin, ExchangeLinkStringReason.BadLogin, ExchangeLinkStringReason.BadEndpoint)
                    refusal = ExchangeLinkStringResult.Refused(r, built.Detail)
                    Return Nothing
                End If
                endpoint = built.Value.Endpoint
                login = built.Value.Login
                If Not IsValidPairingCode(value.PairingCode) Then
                    refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadPairingCode, "c invalid")
                    Return Nothing
                End If
            Else
                If value.Endpoint.Length > 0 Then
                    Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build(value.Endpoint, "", "", "")
                    If Not built.Succeeded Then
                        refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadEndpoint, built.Detail)
                        Return Nothing
                    End If
                    endpoint = built.Value.Endpoint
                End If
                If value.Login.Length > 0 Then
                    Dim built As ExchangeConnectionStringResult = ExchangeConnectionString.Build("example.test:443", "", "", value.Login)
                    If Not built.Succeeded Then
                        refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadLogin, built.Detail)
                        Return Nothing
                    End If
                    login = built.Value.Login
                End If
                If value.PairingCode.Length > 0 AndAlso Not IsValidPairingCode(value.PairingCode) Then
                    refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadPairingCode, "c invalid")
                    Return Nothing
                End If
            End If

            If value.Fingerprint.Length > 0 AndAlso Not ExchangeConnectionString.IsCanonicalFingerprint(value.Fingerprint) Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadFingerprint, "fp invalid")
                Return Nothing
            End If

            Dim parts As New List(Of String)(10)
            If value.Transport = ExchangeLinkTransport.Drive Then
                parts.Add("t=" & ExchangeConnectionString.Escape("drive"))
            End If
            If endpoint.Length > 0 Then parts.Add("x=" & ExchangeConnectionString.Escape(endpoint))
            If value.Fingerprint.Length > 0 Then parts.Add("fp=" & ExchangeConnectionString.Escape(value.Fingerprint))
            If login.Length > 0 Then parts.Add("u=" & ExchangeConnectionString.Escape(login))
            If value.PairingCode.Length > 0 Then parts.Add("c=" & ExchangeConnectionString.Escape(value.PairingCode))
            parts.Add("lid=" & ExchangeConnectionString.Escape(value.LinkId))
            parts.Add("ls=" & ExchangeConnectionString.Escape(ExchangeCircleCrypto.EncodeBase64Url(secretRaw)))
            parts.Add("inv=" & ExchangeConnectionString.Escape(value.InviterDeviceId))
            parts.Add("ik=" & ExchangeConnectionString.Escape(value.InviterKeySha256))
            parts.Add("exp=" & value.ExpiresAtUnix.ToString(CultureInfo.InvariantCulture))

            Dim text As String = Prefix & String.Join("&", parts)
            If ScalarCount(text) > MaxText Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.TooLong, "encoded link exceeds 512 characters")
                Return Nothing
            End If
            Return text
        Finally
            CryptographicOperations.ZeroMemory(secretRaw)
        End Try
    End Function

    ''' <summary>UTF-8 bytes of one FMSLINK1: line with no BOM and no trailing newline.</summary>
    Public Shared Function FormatFileBytes(value As ExchangeLinkStringValue, ByRef refusal As ExchangeLinkStringResult) As Byte()
        Dim text As String = Format(value, refusal)
        If text Is Nothing Then Return Nothing
        Dim bytes As Byte() = StrictUtf8.GetBytes(text)
        If bytes.Length > MaxFileBytes Then
            CryptographicOperations.ZeroMemory(bytes)
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileTooLong, "file exceeds 4096 bytes")
            Return Nothing
        End If
        Return bytes
    End Function

    Public Shared Function TryWriteFile(path As String, value As ExchangeLinkStringValue, ByRef refusal As ExchangeLinkStringResult) As Boolean
        refusal = Nothing
        If String.IsNullOrWhiteSpace(path) Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "path empty")
            Return False
        End If
        Dim bytes As Byte() = FormatFileBytes(value, refusal)
        If bytes Is Nothing Then Return False
        Dim folder As String = IO.Path.GetDirectoryName(path)
        Try
            If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
            Dim temp As String = IO.Path.Combine(If(String.IsNullOrEmpty(folder), ".", folder), ".fmslink-" & Guid.NewGuid().ToString("N") & ".tmp")
            Sza.AtomicFile.AtomicFile.Replace(path, temp,
                Sub(stream As FileStream)
                    TryApplyCurrentUserAcl(temp)
                    stream.Write(bytes, 0, bytes.Length)
                End Sub)
            TryApplyCurrentUserAcl(path)
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "could not write file")
            Return False
        Finally
            CryptographicOperations.ZeroMemory(bytes)
        End Try
    End Function

    ''' <summary>Strict CLI writer (REMOTE-CONTROL 0.29 rule 36, P24): never creates a missing parent folder
    ''' (<see cref="ExchangeLinkStringReason.ParentMissing"/>), refuses an existing target unless
    ''' <paramref name="overwrite"/> is True (<see cref="ExchangeLinkStringReason.FileExists"/>), writes atomically
    ''' via a temp file with current-user-only ACL, and zeroes the encoded bytes.</summary>
    Public Shared Function TryWriteFileStrict(path As String, value As ExchangeLinkStringValue, overwrite As Boolean,
                                              ByRef refusal As ExchangeLinkStringResult) As Boolean
        refusal = Nothing
        If String.IsNullOrWhiteSpace(path) OrElse Directory.Exists(path) Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "path invalid")
            Return False
        End If
        Dim folder As String = IO.Path.GetDirectoryName(path)
        If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.ParentMissing, "parent folder does not exist")
            Return False
        End If
        If Not overwrite AndAlso File.Exists(path) Then
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileExists, "file already exists")
            Return False
        End If
        Dim bytes As Byte() = FormatFileBytes(value, refusal)
        If bytes Is Nothing Then Return False
        Dim temp As String = ""
        Dim cleanManualTemp As Boolean = False
        Try
            temp = IO.Path.Combine(folder, ".fmslink-" & Guid.NewGuid().ToString("N") & ".tmp")
            If overwrite Then
                Sza.AtomicFile.AtomicFile.Replace(path, temp,
                    Sub(stream As FileStream)
                        TryApplyCurrentUserAcl(temp)
                        stream.Write(bytes, 0, bytes.Length)
                    End Sub)
            Else
                ' Sza.AtomicFile.AtomicFile.Replace always overwrites (no overwrite:=False overload), so
                ' overwrite:=False retains FileMode.CreateNew + WriteThrough + Flush(True) +
                ' ExchangeCompat.MoveFile(..., False) to preserve atomic FileExists protection.
                cleanManualTemp = True
                Using stream As New FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                    TryApplyCurrentUserAcl(temp)
                    stream.Write(bytes, 0, bytes.Length)
                    stream.Flush(True)
                End Using
                ExchangeCompat.MoveFile(temp, path, False)
            End If
            TryApplyCurrentUserAcl(path)
            Return True
        Catch ex As IOException
            If Not overwrite AndAlso File.Exists(path) Then
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileExists, "file already exists")
            Else
                refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "could not write file")
            End If
            Return False
        Catch ex As UnauthorizedAccessException
            refusal = ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.FileIoError, "could not write file")
            Return False
        Finally
            CryptographicOperations.ZeroMemory(bytes)
            If cleanManualTemp AndAlso temp.Length > 0 Then
                Try
                    If File.Exists(temp) Then File.Delete(temp)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                End Try
            End If
        End Try
    End Function

    ''' <summary>Best-effort overwrite with zeros and deletion for a consumed .fmslink file.</summary>
    Public Shared Function TryDeleteFile(path As String) As Boolean
        If String.IsNullOrWhiteSpace(path) Then Return True
        Try
            If Not File.Exists(path) Then Return True
            Dim info As New FileInfo(path)
            If info.Length > 0 AndAlso info.Length <= MaxFileBytes Then
                Dim zeros(CInt(info.Length) - 1) As Byte
                File.WriteAllBytes(path, zeros)
            End If
            File.Delete(path)
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return False
        End Try
    End Function

    ' ---------------------------------------------------------------- internals

    Private Shared Function IsNewerMajorPrefix(s As String) As Boolean
        Const head As String = "FMSLINK"
        If s.Length < head.Length + 2 OrElse Not s.StartsWith(head, StringComparison.Ordinal) Then Return False
        Dim colon As Integer = s.IndexOf(":"c)
        If colon <= head.Length Then Return False
        Dim digits As String = s.Substring(head.Length, colon - head.Length)
        For Each c As Char In digits
            If c < "0"c OrElse c > "9"c Then Return False
        Next
        Dim major As Long = 0L
        If Not Long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, major) Then Return False
        Return major >= 2L
    End Function

    Private Shared Function TryParsePositiveUnix(text As String, ByRef value As Long) As Boolean
        value = 0L
        If String.IsNullOrEmpty(text) Then Return False
        For Each c As Char In text
            If c < "0"c OrElse c > "9"c Then Return False
        Next
        If Not Long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, value) Then Return False
        Return value > 0L
    End Function

    Private Shared Sub TryApplyCurrentUserAcl(path As String)
        Try
            Dim user As SecurityIdentifier = WindowsIdentity.GetCurrent().User
            If user Is Nothing Then Return
            Dim sec As New FileSecurity()
            sec.SetAccessRuleProtection(True, False)
            sec.AddAccessRule(New FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow))
            Dim fi As New FileInfo(path)
            fi.SetAccessControl(sec)
        Catch
            ' Best-effort hardening on filesystems that support NTFS ACLs.
        End Try
    End Sub

    Private Shared Function Unescape(s As String, ByRef decoded As String) As ExchangeLinkStringResult
        decoded = Nothing
        Dim bytes As New List(Of Byte)(s.Length)
        Dim i As Integer = 0
        While i < s.Length
            Dim c As Char = s(i)
            If c = "+"c Then
                bytes.Add(32)
            ElseIf c = "%"c Then
                If i + 2 >= s.Length Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadEscape, "incomplete percent escape")
                End If
                Dim hi As Integer = HexValue(s(i + 1))
                Dim lo As Integer = HexValue(s(i + 2))
                If hi < 0 OrElse lo < 0 Then
                    Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadEscape, "invalid percent hex")
                End If
                bytes.Add(CByte(hi * 16 + lo))
                i += 2
            Else
                bytes.Add(CByte(AscW(c) And &H7F))
            End If
            i += 1
        End While
        Try
            decoded = StrictUtf8.GetString(bytes.ToArray())
            Return Nothing
        Catch ex As ArgumentException
            Return ExchangeLinkStringResult.Refused(ExchangeLinkStringReason.BadUtf8, "decoded value is not valid UTF-8")
        End Try
    End Function

    Private Shared Function HexValue(c As Char) As Integer
        If c >= "0"c AndAlso c <= "9"c Then Return AscW(c) - AscW("0"c)
        If c >= "a"c AndAlso c <= "f"c Then Return AscW(c) - AscW("a"c) + 10
        If c >= "A"c AndAlso c <= "F"c Then Return AscW(c) - AscW("A"c) + 10
        Return -1
    End Function

    Private Shared Function ScalarCount(s As String) As Integer
        Dim n As Integer = 0
        For Each ch As Char In s
            If Not Char.IsLowSurrogate(ch) Then n += 1
        Next
        Return n
    End Function

End Class
#End If
