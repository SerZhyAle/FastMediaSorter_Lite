Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Security.Cryptography.X509Certificates
Imports System.Text

''' <summary>Cross-TFM helpers for APIs introduced after .NET Framework 4.8. All members stay Friend so the public API
''' surface stays identical across net48, net8.0-windows, and net10.0-windows.</summary>
Friend NotInheritable Class ExchangeCompat

    Private Sub New()
    End Sub

    Private Const MoveFileReplaceExisting As UInteger = &H1UI
    Private Const MoveFileCopyAllowed As UInteger = &H2UI

#If NETFRAMEWORK Then
    Private Shared ReadOnly HexUpperChars As Char() = "0123456789ABCDEF".ToCharArray()
    Private Shared ReadOnly CachedLatin1 As Encoding = Encoding.GetEncoding(28591)

    <ThreadStatic>
    Private Shared _threadRandom As Random

    <DllImport("kernel32.dll", EntryPoint:="MoveFileExW", SetLastError:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function MoveFileExW(existingFileName As String, newFileName As String, flags As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", EntryPoint:="GetTickCount64")>
    Private Shared Function NativeGetTickCount64() As ULong
    End Function
#End If

    Friend Shared ReadOnly Property TickCount64 As Long
        Get
#If NETFRAMEWORK Then
            Return CLng(NativeGetTickCount64() And &H7FFFFFFFFFFFFFFFUL)
#Else
            Return Environment.TickCount64
#End If
        End Get
    End Property

    Friend Shared Function Sha256(data As Byte()) As Byte()
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
#If NETFRAMEWORK Then
        Using h As Global.System.Security.Cryptography.SHA256 = Global.System.Security.Cryptography.SHA256.Create()
            Return h.ComputeHash(data)
        End Using
#Else
        Return Global.System.Security.Cryptography.SHA256.HashData(data)
#End If
    End Function

    Friend Shared Function HmacSha256(key As Byte(), data As Byte()) As Byte()
        If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
#If NETFRAMEWORK Then
        Using h As New Global.System.Security.Cryptography.HMACSHA256(key)
            Return h.ComputeHash(data)
        End Using
#Else
        Return Global.System.Security.Cryptography.HMACSHA256.HashData(key, data)
#End If
    End Function

    Friend Shared Function RandomBytes(count As Integer) As Byte()
        If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
#If NETFRAMEWORK Then
        If count = 0 Then Return Array.Empty(Of Byte)()
        Dim buf(count - 1) As Byte
        FillRandom(buf)
        Return buf
#Else
        Return RandomNumberGenerator.GetBytes(count)
#End If
    End Function

    Friend Shared Sub FillRandom(data As Byte())
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
#If NETFRAMEWORK Then
        If data.Length = 0 Then Return
        Using rng As RandomNumberGenerator = RandomNumberGenerator.Create()
            rng.GetBytes(data)
        End Using
#Else
        RandomNumberGenerator.Fill(data)
#End If
    End Sub

    Friend Shared Function RandomInt32(toExclusive As Integer) As Integer
        If toExclusive <= 0 Then Throw New ArgumentOutOfRangeException(NameOf(toExclusive))
#If NETFRAMEWORK Then
        If toExclusive = 1 Then Return 0
        Dim range As UInteger = CUInt(toExclusive)
        Dim limit As UInteger = (UInteger.MaxValue - range + 1UI) Mod range
        Dim buf(3) As Byte
        Using rng As RandomNumberGenerator = RandomNumberGenerator.Create()
            Do
                rng.GetBytes(buf)
                Dim sample As UInteger = BitConverter.ToUInt32(buf, 0)
                If sample >= limit Then
                    Return CInt(sample Mod range)
                End If
            Loop
        End Using
#Else
        Return RandomNumberGenerator.GetInt32(toExclusive)
#End If
    End Function

    Friend Shared Function RandomDouble() As Double
#If NETFRAMEWORK Then
        Dim r As Random = _threadRandom
        If r Is Nothing Then
            r = New Random(RandomInt32(Integer.MaxValue))
            _threadRandom = r
        End If
        Return r.NextDouble()
#Else
        Return Random.Shared.NextDouble()
#End If
    End Function

    Friend Shared Function ToHexString(bytes As Byte()) As String
        If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
#If NETFRAMEWORK Then
        Return ToHexString(bytes, 0, bytes.Length)
#Else
        Return Convert.ToHexString(bytes)
#End If
    End Function

    Friend Shared Function ToHexString(bytes As Byte(), offset As Integer, length As Integer) As String
        If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
        If offset < 0 OrElse length < 0 OrElse offset > bytes.Length - length Then Throw New ArgumentOutOfRangeException(NameOf(length))
#If NETFRAMEWORK Then
        If length = 0 Then Return String.Empty
        Dim chars(length * 2 - 1) As Char
        Dim j As Integer = 0
        For i As Integer = offset To offset + length - 1
            Dim b As Integer = bytes(i)
            chars(j) = HexUpperChars(b >> 4)
            chars(j + 1) = HexUpperChars(b And &HF)
            j += 2
        Next
        Return New String(chars)
#Else
        Return Convert.ToHexString(bytes, offset, length)
#End If
    End Function

    Friend Shared Function FromHexString(s As String) As Byte()
        If s Is Nothing Then Throw New ArgumentNullException(NameOf(s))
#If NETFRAMEWORK Then
        If s.Length = 0 Then Return Array.Empty(Of Byte)()
        If (s.Length And 1) <> 0 Then Throw New FormatException("Hex string length must be even.")
        Dim result((s.Length \ 2) - 1) As Byte
        For i As Integer = 0 To result.Length - 1
            Dim hi As Integer = HexValue(s(i * 2))
            Dim lo As Integer = HexValue(s(i * 2 + 1))
            If hi < 0 OrElse lo < 0 Then Throw New FormatException("Input string contains non-hex characters.")
            result(i) = CByte((hi << 4) Or lo)
        Next
        Return result
#Else
        Return Convert.FromHexString(s)
#End If
    End Function

#If NETFRAMEWORK Then
    Private Shared Function HexValue(c As Char) As Integer
        If c >= "0"c AndAlso c <= "9"c Then Return AscW(c) - AscW("0"c)
        If c >= "A"c AndAlso c <= "F"c Then Return AscW(c) - AscW("A"c) + 10
        If c >= "a"c AndAlso c <= "f"c Then Return AscW(c) - AscW("a"c) + 10
        Return -1
    End Function
#End If

    Friend Shared Sub MoveFile(sourceFileName As String, destFileName As String, overwrite As Boolean)
        If sourceFileName Is Nothing Then Throw New ArgumentNullException(NameOf(sourceFileName))
        If destFileName Is Nothing Then Throw New ArgumentNullException(NameOf(destFileName))
#If NETFRAMEWORK Then
        If Not overwrite Then
            File.Move(sourceFileName, destFileName)
            Return
        End If
        If Not MoveFileExW(sourceFileName, destFileName, MoveFileReplaceExisting Or MoveFileCopyAllowed) Then
            Dim err As Integer = Marshal.GetLastWin32Error()
            Dim hr As Integer = If((err And &HFFFF0000) <> 0, err, (err And &HFFFF) Or &H80070000)
            Dim ex As Exception = Marshal.GetExceptionForHR(hr)
            If ex IsNot Nothing Then Throw ex
            Throw New IOException("MoveFileExW failed with Win32 error " & err.ToString(Globalization.CultureInfo.InvariantCulture))
        End If
#Else
        File.Move(sourceFileName, destFileName, overwrite)
#End If
    End Sub

    Friend Shared ReadOnly Property Latin1 As Encoding
        Get
#If NETFRAMEWORK Then
            Return CachedLatin1
#Else
            Return Encoding.Latin1
#End If
        End Get
    End Property

    Friend Shared ReadOnly Property CurrentProcessId As Integer
        Get
#If NETFRAMEWORK Then
            Using p As Process = Process.GetCurrentProcess()
                Return p.Id
            End Using
#Else
            Return Environment.ProcessId
#End If
        End Get
    End Property

    Friend Shared Function LoadCertificate(rawData As Byte()) As X509Certificate2
        If rawData Is Nothing Then Throw New ArgumentNullException(NameOf(rawData))
#If NET9_0_OR_GREATER Then
        Return X509CertificateLoader.LoadCertificate(rawData)
#Else
        Return New X509Certificate2(rawData)
#End If
    End Function

    Friend Shared Function LoadPkcs12(rawData As Byte(), password As String, keyStorageFlags As X509KeyStorageFlags) As X509Certificate2
        If rawData Is Nothing Then Throw New ArgumentNullException(NameOf(rawData))
#If NET9_0_OR_GREATER Then
        Return X509CertificateLoader.LoadPkcs12(rawData, password, keyStorageFlags)
#Else
        Return New X509Certificate2(rawData, password, keyStorageFlags)
#End If
    End Function

    Friend Shared Sub WriteUInt16BigEndian(buffer As Byte(), offset As Integer, value As UShort)
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 OrElse offset > buffer.Length - 2 Then Throw New ArgumentOutOfRangeException(NameOf(offset))
        buffer(offset) = CByte((value >> 8) And &HFFUS)
        buffer(offset + 1) = CByte(value And &HFFUS)
    End Sub

    Friend Shared Sub WriteUInt32BigEndian(buffer As Byte(), offset As Integer, value As UInteger)
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 OrElse offset > buffer.Length - 4 Then Throw New ArgumentOutOfRangeException(NameOf(offset))
        buffer(offset) = CByte((value >> 24) And &HFFUI)
        buffer(offset + 1) = CByte((value >> 16) And &HFFUI)
        buffer(offset + 2) = CByte((value >> 8) And &HFFUI)
        buffer(offset + 3) = CByte(value And &HFFUI)
    End Sub

    Friend Shared Function ReadUInt64BigEndian(buffer As Byte(), Optional offset As Integer = 0) As ULong
        If buffer Is Nothing Then Throw New ArgumentNullException(NameOf(buffer))
        If offset < 0 OrElse offset > buffer.Length - 8 Then Throw New ArgumentOutOfRangeException(NameOf(offset))
        Return (CULng(buffer(offset)) << 56) Or
               (CULng(buffer(offset + 1)) << 48) Or
               (CULng(buffer(offset + 2)) << 40) Or
               (CULng(buffer(offset + 3)) << 32) Or
               (CULng(buffer(offset + 4)) << 24) Or
               (CULng(buffer(offset + 5)) << 16) Or
               (CULng(buffer(offset + 6)) << 8) Or
               CULng(buffer(offset + 7))
    End Function

End Class
