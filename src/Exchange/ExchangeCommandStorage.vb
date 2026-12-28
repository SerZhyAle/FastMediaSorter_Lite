#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text

' FMSWIN-0373 P4. The three files of the command target of ONE account entry, beside that entry's device token, device key and kept
' keys (the folder is the constructor argument; ExchangeCredentialStore.DefaultDirectory is the family, the entry folders sit under it):
'
'   remote-command-grants.json   the controllers the person ticked and their classes (IRemoteControlStore). Plain JSON: it holds public
'                                keys, names and class words, no secret. It NEVER carries the switch - a file that said "on" is read as
'                                off, so no copied, imported or edited file can open the feature (rule 8); the program's own switch is
'                                IExchangeCommandSwitch. A damaged or oversized file reads as no controller (the judge refuses everyone).
'   remote-command-ring.dat      the handled request ids with their answers (IRemoteControlRingStorage, rule 12). An answer can hold
'                                the data of a verb, so the file is protected for the current user (DPAPI) like the device token.
'   remote-commands.log          the person's log of rule 11, one line per request that opened. Size-bounded: when the next line would
'                                pass the bound the file becomes remote-commands.log.1 (replacing the older copy) and a new one starts, so
'                                one rotated copy is kept. Nothing of it goes to the server.
'
' Every write is a temporary file in the same folder and one move, so a crash leaves the old file or the new one, never half. Reading
' creates nothing - no folder, no file (the dormant rule: ExchangeDormancyTests); the first write creates the folder.

''' <summary>The names and the one atomic write of the three files.</summary>
Friend NotInheritable Class ExchangeCommandFiles

    Public Const SettingsFileName As String = "remote-command-grants.json"
    Public Const RingFileName As String = "remote-command-ring.dat"
    Public Const DriveRingFileName As String = "remote-command-drive-ring.dat"
    Public Const LogFileName As String = "remote-commands.log"
    Public Const RotatedLogFileName As String = "remote-commands.log.1"

    Private Sub New()
    End Sub

    ''' <summary>Replaces the file atomically: a temporary file in the same folder, then a move over the old one. Creates the folder.
    ''' Throws IOException or UnauthorizedAccessException; never leaves the temporary file behind.</summary>
    Public Shared Sub WriteAtomic(folder As String, fileName As String, bytes As Byte())
        Directory.CreateDirectory(folder)
        Dim target As String = Path.Combine(folder, fileName)
        Try
            Sza.AtomicFile.AtomicFile.WriteAllBytes(target, bytes)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' Logged here for the callers that only turn it into a False or go on; it is rethrown unchanged.
            ExchangeHost.Current.Log("Exchange: " & fileName & " could not be written: " & ex.GetType().Name)
            Throw
        End Try
    End Sub

    ''' <summary>The bytes of the file, or Nothing when there is none. A file over <paramref name="maxBytes"/> is an IOException:
    ''' a bound on what is read, not a truncation.</summary>
    Public Shared Function ReadBounded(path As String, maxBytes As Integer) As Byte()
        Try
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete)
                If stream.Length > maxBytes Then Throw New IOException("The file is larger than this program reads.")
                Dim bytes(CInt(stream.Length) - 1) As Byte
                stream.ReadExactly(bytes, 0, bytes.Length)
                Return bytes
            End Using
        Catch ex As FileNotFoundException
            Return Nothing
        Catch ex As DirectoryNotFoundException
            Return Nothing
        End Try
    End Function

End Class

''' <summary>The grants of one entry on disk. <see cref="Load"/> reads the file and returns the switch OFF; <see cref="Save"/> writes it
''' with the switch off. Reading creates nothing.</summary>
Friend NotInheritable Class ExchangeCommandSettingsStore
    Implements IRemoteControlStore

    Friend Const MaxBytes As Integer = 1048576

    Private ReadOnly _folder As String

    Public Sub New(folder As String)
        If String.IsNullOrWhiteSpace(folder) Then Throw New ArgumentException("folder", NameOf(folder))
        _folder = folder
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_folder, ExchangeCommandFiles.SettingsFileName)
        End Get
    End Property

    Public Function Load() As RemoteControlSettings Implements IRemoteControlStore.Load
        Try
            Dim bytes As Byte() = ExchangeCommandFiles.ReadBounded(FilePath, MaxBytes)
            If bytes Is Nothing Then Return RemoteControlSettings.Off
            Return RemoteControlSettingsJson.Parse(Encoding.UTF8.GetString(bytes)).WithListening(False)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return RemoteControlSettings.Off
        End Try
    End Function

    ''' <summary>Throws IOException or UnauthorizedAccessException when the file cannot be written; the old file is then intact.</summary>
    Public Sub Save(settings As RemoteControlSettings) Implements IRemoteControlStore.Save
        If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
        Dim text As String = RemoteControlSettingsJson.Serialize(settings.WithListening(False))
        ExchangeCommandFiles.WriteAtomic(_folder, ExchangeCommandFiles.SettingsFileName, Encoding.UTF8.GetBytes(text))
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandSettingsStore)
    End Function

End Class

''' <summary>The ring of handled requests on disk, protected for the current user. A file this user cannot open or one over the bound
''' is an IOException. The target requires a readable ring before a verb can run.</summary>
Friend NotInheritable Class ExchangeCommandRingFile
    Implements IRemoteControlRingStorage

    Friend Const MaxBytes As Integer = 16777216

    Private ReadOnly _folder As String
    Private ReadOnly _fileName As String
    Private ReadOnly _cipher As IExchangeSecretCipher

    ''' <param name="cipher">Nothing protects with DPAPI (current user); a test passes its own.</param>
    Public Sub New(folder As String, Optional cipher As IExchangeSecretCipher = Nothing,
                   Optional fileName As String = ExchangeCommandFiles.RingFileName)
        If String.IsNullOrWhiteSpace(folder) Then Throw New ArgumentException("folder", NameOf(folder))
        If String.IsNullOrWhiteSpace(fileName) Then Throw New ArgumentException("fileName", NameOf(fileName))
        _folder = folder
        _fileName = fileName
        _cipher = If(cipher, ExchangeDpapiCipher.Instance)
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_folder, _fileName)
        End Get
    End Property

    Public Function Read() As String Implements IRemoteControlRingStorage.Read
        Dim blob As Byte() = ExchangeCommandFiles.ReadBounded(FilePath, MaxBytes)
        If blob Is Nothing Then Return Nothing
        If blob.Length = 0 Then Throw New IOException("The ring file is empty.")
        Dim plain As Byte() = Nothing
        Try
            plain = _cipher.Unprotect(blob)
            Return Encoding.UTF8.GetString(plain)
        Catch ex As CryptographicException
            Throw New IOException("The ring file cannot be opened by this user.")
        Finally
            If plain IsNot Nothing Then Array.Clear(plain, 0, plain.Length)
        End Try
    End Function

    Public Sub Write(snapshot As String) Implements IRemoteControlRingStorage.Write
        Dim plain As Byte() = Encoding.UTF8.GetBytes(If(snapshot, String.Empty))
        Try
            If plain.Length > MaxBytes Then Throw New IOException("The ring is larger than this program keeps.")
            Dim blob As Byte() = _cipher.Protect(plain)
            If blob Is Nothing OrElse blob.Length = 0 OrElse blob.Length > MaxBytes Then Throw New IOException("The ring cannot be protected.")
            ExchangeCommandFiles.WriteAtomic(_folder, _fileName, blob)
        Catch ex As CryptographicException
            Throw New IOException("The ring cannot be protected.")
        Finally
            Array.Clear(plain, 0, plain.Length)
        End Try
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandRingFile)
    End Function

End Class

''' <summary>The person's log of rule 11 as a file, and the reader of its last lines for the window that shows them. Size-bounded with
''' one rotated copy. <see cref="Append"/> throws IOException or UnauthorizedAccessException when the line cannot be written (the
''' target reports it and still answers); <see cref="Tail"/> creates nothing and never throws for a missing or unreadable file.</summary>
Friend NotInheritable Class ExchangeCommandLogFile
    Implements IRemoteControlLogSink

    Friend Const DefaultMaxBytes As Integer = 262144
    Friend Const MinMaxBytes As Integer = 64

    ' one process writes and reads these files from several tasks; a lock of the process is enough
    Private Shared ReadOnly Gate As New Object()

    Private ReadOnly _folder As String
    Private ReadOnly _maxBytes As Integer

    Public Sub New(folder As String, Optional maxBytes As Integer = DefaultMaxBytes)
        If String.IsNullOrWhiteSpace(folder) Then Throw New ArgumentException("folder", NameOf(folder))
        _folder = folder
        _maxBytes = Math.Max(MinMaxBytes, maxBytes)
    End Sub

    Public ReadOnly Property FilePath As String
        Get
            Return Path.Combine(_folder, ExchangeCommandFiles.LogFileName)
        End Get
    End Property

    Public ReadOnly Property RotatedFilePath As String
        Get
            Return Path.Combine(_folder, ExchangeCommandFiles.RotatedLogFileName)
        End Get
    End Property

    Public Sub Append(line As String) Implements IRemoteControlLogSink.Append
        If line Is Nothing Then Return
        Dim text As String = line.Replace(vbCr, " ").Replace(vbLf, " ") & vbCrLf
        Dim bytes As Byte() = Encoding.UTF8.GetBytes(text)
        SyncLock Gate
            Directory.CreateDirectory(_folder)
            Dim current As New FileInfo(FilePath)
            If current.Exists AndAlso current.Length > 0 AndAlso current.Length + bytes.Length > _maxBytes Then
                ExchangeCompat.MoveFile(FilePath, RotatedFilePath, True)
            End If
            Using stream As New FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite Or FileShare.Delete)
                stream.Write(bytes, 0, bytes.Length)
            End Using
        End SyncLock
    End Sub

    ''' <summary>The last <paramref name="count"/> lines, oldest first, taken from the rotated copy and the current file. Nothing is
    ''' created; a file that is missing or cannot be read contributes no line.</summary>
    Public Function Tail(count As Integer) As IReadOnlyList(Of String)
        Dim lines As New List(Of String)()
        If count <= 0 Then Return lines.AsReadOnly()
        SyncLock Gate
            ReadLinesInto(lines, RotatedFilePath)
            ReadLinesInto(lines, FilePath)
        End SyncLock
        Dim skip As Integer = Math.Max(0, lines.Count - count)
        Return lines.GetRange(skip, lines.Count - skip).AsReadOnly()
    End Function

    Private Sub ReadLinesInto(lines As List(Of String), path As String)
        Try
            If Not File.Exists(path) Then Return
            Dim limit As Long = Math.Max(65536L, CLng(_maxBytes) * 2L)
            Dim text As String = String.Empty
            Dim cut As Boolean = False
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim length As Long = stream.Length
                Dim take As Long = Math.Min(length, limit)
                cut = take < length
                stream.Seek(length - take, SeekOrigin.Begin)
                Dim buffer(CInt(take) - 1) As Byte
                Dim done As Integer = 0
                While done < buffer.Length
                    Dim n As Integer = stream.Read(buffer, done, buffer.Length - done)
                    If n <= 0 Then Exit While
                    done += n
                End While
                text = Encoding.UTF8.GetString(buffer, 0, done)
            End Using
            Dim parts As String() = text.Split(New Char() {ControlChars.Lf})
            For i As Integer = If(cut, 1, 0) To parts.Length - 1
                Dim part As String = parts(i).TrimEnd(ControlChars.Cr)
                If part.Length > 0 Then lines.Add(part)
            Next
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return
        End Try
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangeCommandLogFile)
    End Function

End Class
#End If
