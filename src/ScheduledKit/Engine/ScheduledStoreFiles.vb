Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading

' The shared store of contract SCHEDULED-OPERATIONS 0.1 (ticket FMSWIN-0936, rules 1-9): where the folder is, its layout
' gate (store.json), the write lock and the replace that every write of a definition, a run state or a password blob goes
' through, and the patch that keeps every member a writer does not own.
'
' The default folder of ScheduledStore is SharedFolder; the old per-program folder is carried in once by ScheduledImport
' (rule 29, FMSWIN-0935) before the first arm. The environment override of rule 1 lets a test point at a temporary store.

''' <summary>A write that did not happen, and why (rules 3, 5, 7, 9).</summary>
Friend Enum ScheduledSaveOutcome
    Saved = 0
    ''' <summary>The file's revision is not the one the editor loaded: another program saved it in between.</summary>
    ChangedElsewhere = 1
    ''' <summary>The operation the editor loaded is gone from the store.</summary>
    Removed = 2
    ''' <summary>The operation is held (made by a newer version): nothing of it is written.</summary>
    Held = 3
    ''' <summary>The write lock was not obtained within 5 seconds.</summary>
    Busy = 4
    ''' <summary>store.json says the layout is newer than this program: nothing is written.</summary>
    StoreTooNew = 5
End Enum

''' <summary>The write lock was not obtained in time (rule 3).</summary>
Friend NotInheritable Class ScheduledStoreBusyException
    Inherits IOException

    Friend Sub New()
        MyBase.New("The scheduled operations store is busy.")
    End Sub
End Class

Friend Module ScheduledStoreFiles

    ''' <summary>The folder layout this program implements (store.json version, rule 5).</summary>
    Friend Const SupportedLayoutVersion As Integer = 1
    ''' <summary>The operation schema this program implements (operation version, rule 7).</summary>
    Friend Const SupportedOperationVersion As Integer = 1
    ''' <summary>The environment variable that names another store folder (rule 1).</summary>
    Friend Const FolderVariable As String = "SZA_SCHEDULED_OPERATIONS_DIR"
    Friend Const StoreFileName As String = "store.json"
    Friend Const LockFileName As String = "write.lock"
    ''' <summary>The halt detail of a held operation: a code, composed into words when shown.</summary>
    Friend Const NewerVersionCode As String = "newer-version"

    Private ReadOnly LockRetry As TimeSpan = TimeSpan.FromMilliseconds(50)
    Private ReadOnly LockTimeout As TimeSpan = TimeSpan.FromSeconds(5)
    Private ReadOnly WriteOptions As New JsonSerializerOptions With {.WriteIndented = True}

    ''' <summary>The folder the environment names, or "" when it names none.</summary>
    Friend Function FolderOverride() As String
        Dim named As String = Environment.GetEnvironmentVariable(FolderVariable)
        If String.IsNullOrWhiteSpace(named) Then Return ""
        Try
            Return Path.GetFullPath(named.Trim())
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is PathTooLongException OrElse TypeOf ex Is System.Security.SecurityException
            Return ""
        End Try
    End Function

    ''' <summary>%USERPROFILE%\SZA\ScheduledOperations, the profile folder asked of the system (rule 1), or the override.</summary>
    Friend Function SharedFolder() As String
        Dim named As String = FolderOverride()
        If named.Length > 0 Then Return named
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SZA", "ScheduledOperations")
    End Function

    Private Const AppModelErrorNoPackage As Integer = 15700
    Private Const ErrorInsufficientBuffer As Integer = 122

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Function GetCurrentPackageFullName(ByRef length As UInteger, name As Char()) As Integer
    End Function

    ''' <summary>True when this process has a package identity (MSIX).</summary>
    Friend Function IsPackagedProcess() As Boolean
        Dim length As UInteger = 0UI
        Dim answer As Integer = GetCurrentPackageFullName(length, Nothing)
        If answer <> AppModelErrorNoPackage AndAlso answer <> ErrorInsufficientBuffer Then
            Throw New System.ComponentModel.Win32Exception(answer)
        End If
        Return answer = ErrorInsufficientBuffer
    End Function

    ''' <summary>Where the backup runs of one store keep their event and stop files: private run artifacts in the temporary
    ''' folder, keyed by the store, because rule 2 names everything the store itself may hold.</summary>
    Friend Function BackupRunFolder(storeFolder As String) As String
        Dim full As String = Path.TrimEndingDirectorySeparator(Path.GetFullPath(storeFolder))
        Dim storeKey As String = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToUpperInvariant())))
        Return Path.Combine(Path.GetTempPath(), "Sza.ScheduledKit", storeKey, "backup-runs")
    End Function

    ''' <summary>True when a packaged copy must refuse the folder: its writes under the profile's AppData would be
    ''' virtualized away from the other program (rule 1).</summary>
    Friend Function IsRefusedForPackaged(folder As String, isPackaged As Boolean) As Boolean
        If Not isPackaged OrElse String.IsNullOrWhiteSpace(folder) Then Return False
        Dim appData As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData")
        Return IsInside(folder, appData)
    End Function

    Friend Function IsInside(folder As String, parent As String) As Boolean
        Try
            Dim full As String = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            Dim root As String = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            Return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return False
        End Try
    End Function

    ''' <summary>The layout version of store.json: a missing or unreadable file, or a missing member, is layout 1 (rule 5,
    ''' formats section 1). Reads, never writes.</summary>
    Friend Function ReadLayoutVersion(folder As String) As Integer
        Dim file As String = Path.Combine(folder, StoreFileName)
        If Not System.IO.File.Exists(file) Then Return 1
        Try
            Dim root As JsonObject = TryCast(JsonNode.Parse(System.IO.File.ReadAllText(file, Encoding.UTF8)), JsonObject)
            Return ReadInteger(root, "version", 1)
        Catch ex As Exception When TypeOf ex Is JsonException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled operations: store.json could not be read (" & ex.GetType().Name & ")")
            Return 1
        End Try
    End Function

    ''' <summary>An integer member, or <paramref name="fallback"/> when it is absent or not an integer.</summary>
    Friend Function ReadInteger(root As JsonObject, name As String, fallback As Integer) As Integer
        If root Is Nothing Then Return fallback
        Dim node As JsonNode = Nothing
        If Not root.TryGetPropertyValue(name, node) OrElse node Is Nothing Then Return fallback
        Dim value As JsonValue = TryCast(node, JsonValue)
        If value Is Nothing Then Return fallback
        Dim number As Integer
        If value.TryGetValue(Of Integer)(number) Then Return number
        Dim wide As Long
        If value.TryGetValue(Of Long)(wide) Then Return If(wide > Integer.MaxValue, Integer.MaxValue, If(wide < Integer.MinValue, Integer.MinValue, CInt(wide)))
        Dim real As Double
        If value.TryGetValue(Of Double)(real) AndAlso Not Double.IsNaN(real) Then
            If real >= Integer.MaxValue Then Return Integer.MaxValue
            If real <= Integer.MinValue Then Return Integer.MinValue
            Return CInt(Math.Floor(real))
        End If
        Return fallback
    End Function

    ''' <summary>A string member, or "" when it is absent or not a string.</summary>
    Friend Function ReadText(root As JsonObject, name As String) As String
        If root Is Nothing Then Return ""
        Dim node As JsonNode = Nothing
        If Not root.TryGetPropertyValue(name, node) OrElse node Is Nothing Then Return ""
        Dim value As JsonValue = TryCast(node, JsonValue)
        Dim text As String = Nothing
        If value IsNot Nothing AndAlso value.TryGetValue(Of String)(text) Then Return If(text, "")
        Return ""
    End Function

    ''' <summary>Opens write.lock for writing, sharing with nobody, retrying every 50 ms for up to 5 s (rule 3). The caller
    ''' disposes the handle as soon as its one read, patch and replace is done; the system releases it if the process ends.</summary>
    ''' <exception cref="ScheduledStoreBusyException">The lock was not obtained in time.</exception>
    Friend Function AcquireWriteLock(folder As String) As FileStream
        Directory.CreateDirectory(folder)
        Dim file As String = Path.Combine(folder, LockFileName)
        Dim clock As Stopwatch = Stopwatch.StartNew()
        Do
            Try
                Return New FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None)
            Catch ex As IOException When clock.Elapsed < LockTimeout
                Thread.Sleep(LockRetry)
            Catch ex As IOException
                Throw New ScheduledStoreBusyException()
            End Try
        Loop
    End Function

    ''' <summary>The temporary name no other writer can choose: the target's name, a dot, 8 random hex digits, ".tmp".</summary>
    Friend Function TemporaryNameFor(target As String) As String
        Return target & "." & Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant() & ".tmp"
    End Function

    ''' <summary>Writes the whole text to a temporary name in the same folder, flushes it and replaces the target in one
    ''' step. Called inside the write lock.</summary>
    Friend Sub ReplaceText(target As String, text As String)
        ReplaceBytes(target, New UTF8Encoding(False).GetBytes(text))
    End Sub

    Friend Sub ReplaceBytes(target As String, content As Byte())
        Dim temp As String = TemporaryNameFor(target)
        Try
            Using stream As New FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                stream.Write(content, 0, content.Length)
                stream.Flush(True)
            End Using
            If System.IO.File.Exists(target) Then
                System.IO.File.Replace(temp, target, Nothing)
            Else
                System.IO.File.Move(temp, target)
            End If
        Catch
            Try
                If System.IO.File.Exists(temp) Then System.IO.File.Delete(temp)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            End Try
            Throw
        End Try
    End Sub

    Friend Function ToText(root As JsonObject) As String
        Return root.ToJsonString(WriteOptions)
    End Function

    ''' <summary>Applies <paramref name="patch"/> to <paramref name="target"/> member by member: an object meets an object
    ''' member by member at every depth, anything else replaces the member. A member of the target the patch does not name
    ''' keeps its value (rule 8).</summary>
    Friend Sub MergeInto(target As JsonObject, patch As JsonObject)
        If target Is Nothing OrElse patch Is Nothing Then Return
        For Each pair As KeyValuePair(Of String, JsonNode) In patch.ToList()
            Dim existing As JsonNode = Nothing
            Dim incoming As JsonObject = TryCast(pair.Value, JsonObject)
            If incoming IsNot Nothing AndAlso target.TryGetPropertyValue(pair.Key, existing) AndAlso TypeOf existing Is JsonObject Then
                MergeInto(DirectCast(existing, JsonObject), incoming)
            Else
                target(pair.Key) = If(pair.Value Is Nothing, Nothing, pair.Value.DeepClone())
            End If
        Next
    End Sub

End Module
