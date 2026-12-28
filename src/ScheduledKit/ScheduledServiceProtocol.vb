Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Diagnostics.Eventing.Reader
Imports System.Globalization
Imports System.IO
Imports System.Security.Principal
Imports System.Text
Imports System.Text.Json

''' <summary>The result of an explicit service-management action. Messages contain no credentials.</summary>
Public NotInheritable Class ScheduledServiceResult
    Friend Sub New(exitCode As Integer, message As String)
        Me.ExitCode = exitCode
        Me.Message = message
    End Sub

    Public ReadOnly Property ExitCode As Integer
    Public ReadOnly Property Message As String
    Public ReadOnly Property Success As Boolean
        Get
            Return ExitCode = 0
        End Get
    End Property
End Class

Public Enum ScheduledServicePageState
    Gone
    Running
    Starting
    Stopped
    CannotLogOn
    Stopping
    OtherProgram
    Unknown
End Enum

''' <summary>The SCM state and product recorded for this store, for a host's scheduled operations page.</summary>
Public NotInheritable Class ScheduledServiceInfo
    Friend Sub New(state As ScheduledServicePageState, serviceState As ScheduledServicePageState,
                   product As String, errorCode As Integer)
        Me.State = state
        Me.ServiceState = serviceState
        Me.Product = product
        Me.ErrorCode = errorCode
    End Sub

    Public ReadOnly Property State As ScheduledServicePageState
    ''' <summary>The underlying SCM state, including when another product owns the service.</summary>
    Public ReadOnly Property ServiceState As ScheduledServicePageState
    Public ReadOnly Property Product As String
    Public ReadOnly Property ErrorCode As Integer
End Class

''' <summary>The service manager's "unable to log on" event (7038, System log), readable without elevation.</summary>
Friend NotInheritable Class ScheduledServiceLogonEvents
    Private Sub New()
    End Sub

    ''' <summary>Nothing for a name that cannot be quoted in the query. The codes are the refusals a new password
    ''' answers: wrong name or password (1326), expired (1330), must be changed (1907).</summary>
    Friend Shared Function Query(serviceName As String, sinceUtc As DateTime) As String
        If String.IsNullOrWhiteSpace(serviceName) OrElse serviceName.Contains("'"c) Then Return Nothing
        Return "*[System[Provider[@Name='Service Control Manager'] and EventID=7038 and TimeCreated[@SystemTime>='" &
            sinceUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) & "']] and " &
            "EventData[Data[@Name='param1']='" & serviceName & "' and (Data[@Name='param3']='%%1326' or " &
            "Data[@Name='param3']='%%1330' or Data[@Name='param3']='%%1907')]]"
    End Function

    Friend Shared Function PasswordRefused(serviceName As String, sinceUtc As DateTime) As Boolean
        Dim text As String = Query(serviceName, sinceUtc)
        If text Is Nothing Then Return False
        Try
            Using reader As New EventLogReader(New EventLogQuery("System", PathType.LogName, text) With {.ReverseDirection = True}),
                  found As EventRecord = reader.ReadEvent()
                Return found IsNot Nothing
            End Using
        Catch ex As Exception When TypeOf ex Is EventLogException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled service: the system log could not be read (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function
End Class

Friend NotInheritable Class ScheduledServiceArguments
    Friend Const RegisterSwitch As String = "--scheduled-service-register"
    Friend Const PasswordSwitch As String = "--scheduled-service-password"
    Friend Const ResultPrefix As String = "scheduled-service-result-"
    Friend Const DoesNotExist As Integer = 1060
    Friend Const LogonFailure As Integer = 1069

    Friend Property Verb As String
    Friend Property Sid As String
    Friend Property Account As String
    Friend Property Image As String
    Friend Property Store As String
    Friend Property ResultPath As String

    Friend Shared Function IsVerb(value As String) As Boolean
        Return value = RegisterSwitch OrElse value = PasswordSwitch
    End Function

    Friend Function ToArguments() As String()
        Dim args As New List(Of String) From {Verb, "--sid", Sid, "--account", Account, "--image", Image,
                                              "--result", ResultPath}
        If Not String.IsNullOrEmpty(Store) Then args.AddRange({"--store", Store})
        Return args.ToArray()
    End Function

    Friend Shared Function TryParse(args As String(), ByRef result As ScheduledServiceArguments) As Boolean
        result = Nothing
        If args Is Nothing OrElse args.Length = 0 OrElse Not IsVerb(args(0)) OrElse args.Length Mod 2 <> 1 Then Return False
        Dim parts As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For i As Integer = 1 To args.Length - 1 Step 2
            If Not {"--sid", "--account", "--image", "--result", "--store"}.Contains(args(i)) OrElse
               String.IsNullOrWhiteSpace(args(i + 1)) OrElse Not parts.TryAdd(args(i), args(i + 1)) Then Return False
        Next
        If Not {"--sid", "--account", "--image", "--result"}.All(Function(key) parts.ContainsKey(key)) Then Return False
        Try
            Dim sid As New SecurityIdentifier(parts("--sid"))
            If Not IsPersonSid(sid) Then Return False
            If Not FullPath(parts("--image")) OrElse Not FullPath(parts("--result")) Then Return False
            If Not ValidResultName(parts("--result")) Then Return False
            If parts.ContainsKey("--store") AndAlso Not FullPath(parts("--store")) Then Return False
            If parts("--account").Any(Function(c) Char.IsControl(c)) Then Return False
            result = New ScheduledServiceArguments With {
                .Verb = args(0), .Sid = sid.Value, .Account = parts("--account"),
                .Image = parts("--image"), .ResultPath = parts("--result"), .Store = parts.GetValueOrDefault("--store")}
            Return True
        Catch ex As ArgumentException
            Return False
        End Try
    End Function

    Friend Shared Function IsPersonSid(sid As SecurityIdentifier) As Boolean
        Return sid IsNot Nothing AndAlso (sid.IsAccountSid() OrElse sid.Value.StartsWith("S-1-12-1-", StringComparison.Ordinal))
    End Function

    Friend Shared Function FullPath(value As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(value) AndAlso Path.IsPathFullyQualified(value) AndAlso
            Not value.Any(Function(c) Char.IsControl(c) OrElse c = """"c) AndAlso
            Not value.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not value.StartsWith("\\.\", StringComparison.Ordinal)
    End Function

    Private Shared Function ValidResultName(pathValue As String) As Boolean
        Dim name As String = Path.GetFileNameWithoutExtension(pathValue)
        Dim nonce As Guid
        Return Path.GetExtension(pathValue) = ".json" AndAlso name.StartsWith(ResultPrefix, StringComparison.Ordinal) AndAlso
            Guid.TryParseExact(name.Substring(ResultPrefix.Length), "N", nonce)
    End Function

    Friend Shared Function NewResultPath() As String
        Return Path.Combine(Path.GetTempPath(), ResultPrefix & Guid.NewGuid().ToString("N") & ".json")
    End Function

    ''' <summary>Quotes one Windows argv element, including a final backslash before a closing quote.</summary>
    Friend Shared Function Quote(value As String) As String
        Dim text As New StringBuilder()
        text.Append(""""c)
        Dim slashes As Integer
        For Each ch As Char In value
            If ch = "\"c Then
                slashes += 1
                Continue For
            End If
            text.Append("\"c, If(ch = """"c, slashes * 2 + 1, slashes))
            slashes = 0
            text.Append(ch)
        Next
        text.Append("\"c, slashes * 2)
        text.Append(""""c)
        Return text.ToString()
    End Function

    Friend Shared Function ImageCommand(image As String, folder As String) As String
        Dim command As String = Quote(image) & " " & ScheduledServiceRuntime.ServiceSwitch
        If Not String.IsNullOrEmpty(folder) Then command &= " --store " & Quote(folder)
        Return command
    End Function

    Friend Shared Sub WriteResult(pathValue As String, result As ScheduledServiceResult)
        ' Create a new nonce-named file; the elevated process never truncates an existing caller-selected file.
        Using stream As New FileStream(pathValue, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            JsonSerializer.Serialize(stream, New With {.exitCode = result.ExitCode, .message = result.Message})
            stream.Flush(True)
        End Using
    End Sub

    Friend Shared Function ReadResult(pathValue As String, processExitCode As Integer) As ScheduledServiceResult
        Try
            Using document As JsonDocument = JsonDocument.Parse(File.ReadAllText(pathValue))
                Dim root As JsonElement = document.RootElement
                Dim code As Integer
                Dim message As JsonElement
                Dim field As JsonElement
                If root.ValueKind = JsonValueKind.Object AndAlso root.TryGetProperty("exitCode", field) AndAlso
                   field.ValueKind = JsonValueKind.Number AndAlso field.TryGetInt32(code) AndAlso
                   root.TryGetProperty("message", message) AndAlso message.ValueKind = JsonValueKind.String AndAlso
                   code = processExitCode Then Return New ScheduledServiceResult(code, message.GetString())
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is JsonException
            AppFileLogger.WriteLine("Scheduled service: helper result could not be read (" & ex.GetType().Name & ")")
        End Try
        Return New ScheduledServiceResult(13, "The service helper did not return a valid result. Check the service status and retry.")
    End Function

    Friend Shared Function IsGone(status As ScheduledServiceStatus) As Boolean
        Return status.State = ScheduledServiceRunState.Gone AndAlso
            (status.QueryError = 0 OrElse status.QueryError = DoesNotExist)
    End Function

    Friend Shared Function Preflight(packaged As Boolean, x64 As Boolean, componentOn As Boolean,
                                     record As ScheduledServiceRecord, status As ScheduledServiceStatus) As ScheduledServiceResult
        If packaged Then Return New ScheduledServiceResult(50, "Service registration requires the non-Store copy of this program.")
        If Not x64 Then Return New ScheduledServiceResult(50, "Service registration requires the x64 copy of this program.")
        If Not componentOn Then Return New ScheduledServiceResult(50, "Turn on scheduled operations before registering the service.")
        If record IsNot Nothing AndAlso record.NamesService AndAlso Not IsGone(status) Then
            Return New ScheduledServiceResult(If(status.QueryError = 0, 1073, status.QueryError),
                                              record.Product & "'s service is already registered for your list.")
        End If
        Return New ScheduledServiceResult(0, "")
    End Function

    Friend Shared Function PageStatus(record As ScheduledServiceRecord, status As ScheduledServiceStatus,
                                      product As String, Optional passwordRefused As Boolean = False) As ScheduledServiceInfo
        If record Is Nothing OrElse Not record.NamesService Then
            Return New ScheduledServiceInfo(ScheduledServicePageState.Gone, ScheduledServicePageState.Gone, "", 0)
        End If
        Dim state As ScheduledServicePageState
        If IsGone(status) Then
            state = ScheduledServicePageState.Gone
        ElseIf status.QueryError <> 0 Then
            state = ScheduledServicePageState.Unknown
        Else
            Select Case status.State
                Case ScheduledServiceRunState.Running : state = ScheduledServicePageState.Running
                Case ScheduledServiceRunState.StartPending : state = ScheduledServicePageState.Starting
                Case ScheduledServiceRunState.StopPending : state = ScheduledServicePageState.Stopping
                Case ScheduledServiceRunState.Stopped
                    state = If(passwordRefused OrElse status.Win32ExitCode = LogonFailure,
                               ScheduledServicePageState.CannotLogOn, ScheduledServicePageState.Stopped)
                Case Else : state = ScheduledServicePageState.Unknown
            End Select
        End If
        Dim other As Boolean = state <> ScheduledServicePageState.Gone AndAlso
            Not String.Equals(record.Product, product, StringComparison.OrdinalIgnoreCase)
        Return New ScheduledServiceInfo(If(other, ScheduledServicePageState.OtherProgram, state), state, record.Product,
                                        If(status.QueryError <> 0, status.QueryError, CInt(Math.Min(status.Win32ExitCode, CUInt(Integer.MaxValue)))))
    End Function
End Class
