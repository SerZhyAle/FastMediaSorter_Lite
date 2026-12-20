Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

' SCHEDULED-OPERATIONS rules 11, 15, 16, formats section 2. The open handle is the election.
Friend NotInheritable Class ScheduledElection
    Implements IDisposable

    ''' <summary>The product id this process writes into the election notice and the store's change marks; the host sets
    ''' its own at startup (FMSWIN-0942: the Share Manager's ShareManagerScheduledHost.Install).</summary>
    Friend Shared Property Product As String = "Sza.ScheduledKit"
    Private ReadOnly folder As String
    Private handle As FileStream
    Private startedAt As DateTime

    Friend Sub New(folder As String)
        Me.folder = folder
    End Sub

    Friend ReadOnly Property IsHosting As Boolean
        Get
            Return handle IsNot Nothing
        End Get
    End Property

    Friend Property HostProduct As String = ""
    Friend Property Capabilities As String() = Array.Empty(Of String)()
    Friend Property Unavailable As Boolean

    ''' <summary>The <c>kind</c> this process writes into host.json: <c>app</c> or <c>service</c> (rule 31, FMSWIN-0953).</summary>
    Friend Property Kind As String = "app"
    Friend Property OfferedCapabilities As String() = {"copy", "move", "delete", "archive", "fill_free_space", "backup",
                                                       "backup_dated", "side:path", "side:resource", "side:drive"}

    ''' <summary>The holder's <c>kind</c> from the last notice read: <c>app</c> when the member is absent (formats section 2),
    ''' empty when the notice could not be read.</summary>
    Friend Property HostKind As String = ""

    ''' <summary>The holder's process id from the last notice read; 0 when unknown.</summary>
    Friend Property HostPid As Integer

    ''' <summary>True when the last failed open was a sharing violation: another process holds host.json (S2).</summary>
    Friend Property LastOpenWasHeld As Boolean

    Friend Function TryAcquire(now As DateTime) As Boolean
        If IsHosting Then Return True
        Unavailable = False
        LastOpenWasHeld = False
        Try
            Directory.CreateDirectory(folder)
            handle = New FileStream(Path.Combine(folder, "host.json"), FileMode.OpenOrCreate,
                                    FileAccess.ReadWrite, FileShare.Read)
        Catch ex As IOException When (ex.HResult And &HFFFF) = 32 OrElse (ex.HResult And &HFFFF) = 33
            LastOpenWasHeld = True
            ReadNotice()
            Return False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Unavailable = True
            HostProduct = ""
            HostKind = ""
            HostPid = 0
            Return False
        End Try
        Try
            startedAt = now
            WriteNotice(OfferedCapabilities)
            HostProduct = Product
            HostKind = Kind
            HostPid = Environment.ProcessId
            Capabilities = OfferedCapabilities
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Dispose()
            Unavailable = True
            Return False
        End Try
    End Function

    ''' <summary>Refresh the running service's capabilities while keeping the same election handle and start time.</summary>
    Friend Function RefreshCapabilities(available As String()) As Boolean
        If Not IsHosting Then Return False
        OfferedCapabilities = available
        If Capabilities.SequenceEqual(available) Then Return False
        Try
            WriteNotice(available)
            Capabilities = available
            Return True
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.LogException("Scheduled operations: refreshing host capabilities", ex)
            Return False
        End Try
    End Function

    Private Sub WriteNotice(available As String())
        Using process As Process = Process.GetCurrentProcess()
            Dim notice = New With {
                .version = 1, .product = Product, .productVersion = AppFileLogger.VersionText(),
                .kind = Kind, .pid = process.Id, .session = process.SessionId,
                .machine = Environment.MachineName, .startedAt = ScheduledJson.FormatTime(startedAt),
                .capabilities = available}
            Dim bytes As Byte() = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(notice))
            handle.Position = 0
            handle.SetLength(0)
            handle.Write(bytes, 0, bytes.Length)
            handle.Flush(True)
        End Using
    End Sub

    Friend Sub ReadNotice()
        Try
            Using stream As New FileStream(Path.Combine(folder, "host.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Dim notice As JsonObject = TryCast(JsonNode.Parse(stream, New JsonNodeOptions With {.PropertyNameCaseInsensitive = True}), JsonObject)
                HostProduct = ScheduledStoreFiles.ReadText(notice, "product")
                Dim kindNode As JsonNode = Nothing
                If notice Is Nothing Then
                    HostKind = ""
                ElseIf Not notice.TryGetPropertyValue("kind", kindNode) OrElse kindNode Is Nothing Then
                    HostKind = "app"
                Else
                    HostKind = ScheduledStoreFiles.ReadText(notice, "kind")
                End If
                HostPid = ScheduledStoreFiles.ReadInteger(notice, "pid", 0)
                Dim entries As JsonArray = TryCast(notice?("capabilities"), JsonArray)
                Dim known As New List(Of String)()
                If entries IsNot Nothing Then
                    For Each entry In entries
                        Dim value As JsonValue = TryCast(entry, JsonValue)
                        Dim text As String = Nothing
                        If value IsNot Nothing AndAlso value.TryGetValue(Of String)(text) Then known.Add(text)
                    Next
                End If
                Capabilities = known.ToArray()
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            HostProduct = ""
            HostKind = ""
            HostPid = 0
            Capabilities = Array.Empty(Of String)()
        End Try
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If handle IsNot Nothing Then
            handle.Dispose()
            handle = Nothing
        End If
        HostProduct = ""
        HostKind = ""
        HostPid = 0
        Capabilities = Array.Empty(Of String)()
    End Sub
End Class
