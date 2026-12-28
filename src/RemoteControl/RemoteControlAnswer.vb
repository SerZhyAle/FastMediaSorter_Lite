#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text
Imports System.Text.Json

' REMOTE-CONTROL 0.6 rule 5 (the answer) and rule 13 (the status and exit of a refusal): the clear payload of a
' command-result, built here and sealed to the controller alone by the binding (P4).
'
' The clear answer is one JSON object: v 1, status, exit, and when present reason, message, data, truncated. It does not
' carry the request id: the id is in the frame and in the box context (command-result:<requestId>). A caller that wants it
' echoed passes it to ToClearJson, and the object then gains the member requestId.

''' <summary>The answer of a target to one request. Immutable.</summary>
Public NotInheritable Class RemoteControlAnswer

    Public ReadOnly Property Status As RemoteControlStatus

    ''' <summary>The exit code of APP-COMMANDS rule 11.</summary>
    Public ReadOnly Property ExitCode As Integer

    ''' <summary>A closed token (APP-COMMANDS rule 12 or rule 13 here), or Nothing for done and accepted.</summary>
    Public ReadOnly Property Reason As String

    ''' <summary>One English sentence for the log; never shown by a controller.</summary>
    Public ReadOnly Property Message As String

    ''' <summary>The verb's returns[] as one JSON object text, or Nothing.</summary>
    Public ReadOnly Property DataJson As String

    ''' <summary>True when data was cut to fit the 65536-byte bound.</summary>
    Public ReadOnly Property Truncated As Boolean

    Private Sub New(status As RemoteControlStatus, exitCode As Integer, reason As String, message As String, dataJson As String, truncated As Boolean)
        Me.Status = status
        Me.ExitCode = exitCode
        Me.Reason = reason
        Me.Message = message
        Me.DataJson = dataJson
        Me.Truncated = truncated
    End Sub

    ''' <summary>An answer with the given pair. dataJson must be one JSON object, else it is dropped; the message is cut to
    ''' 512 characters.</summary>
    Public Shared Function Create(status As RemoteControlStatus, exitCode As Integer, reason As String, message As String, dataJson As String,
                                  Optional truncated As Boolean = False) As RemoteControlAnswer
        Dim cleanMessage As String = message
        If cleanMessage IsNot Nothing AndAlso cleanMessage.Length > RemoteControlLimits.MaxMessageLength Then cleanMessage = cleanMessage.Substring(0, RemoteControlLimits.MaxMessageLength)
        Return New RemoteControlAnswer(status, exitCode, If(String.IsNullOrEmpty(reason), Nothing, reason), cleanMessage, NormalizeData(dataJson), truncated)
    End Function

    ''' <summary>A refusal of the closed set with its status, exit, token and sentence (rule 13).</summary>
    Public Shared Function FromRefusal(refusal As RemoteControlRefusal) As RemoteControlAnswer
        If refusal Is Nothing Then Throw New ArgumentNullException(NameOf(refusal))
        Return New RemoteControlAnswer(refusal.Status, refusal.ExitCode, refusal.Token, refusal.Message, Nothing, False)
    End Function

    ''' <summary>The verb ran and finished: status done, exit 0, with the verb's returns[] as data. Rule 5 (0.12, rule 27:
    ''' <c>device exec</c>): <paramref name="truncated"/> marks data cut to the payload bound.</summary>
    Public Shared Function Done(Optional dataJson As String = Nothing, Optional truncated As Boolean = False, Optional message As String = Nothing) As RemoteControlAnswer
        Return Create(RemoteControlStatus.Done, 0, Nothing, message, dataJson, truncated)
    End Function

    ''' <summary>The verb was started and finishes later (a wait: accepted verb): status accepted, exit 0, with optional
    ''' <paramref name="dataJson"/> (such as <c>returns</c> on <c>device restart</c>) and diagnostic <paramref name="message"/>.</summary>
    Public Shared Function Accepted(Optional dataJson As String = Nothing, Optional message As String = Nothing) As RemoteControlAnswer
        Return Create(RemoteControlStatus.Accepted, 0, Nothing, message, dataJson)
    End Function

    ''' <summary>The verb ran and the operation failed (exit 1 unless the verb says another).</summary>
    Public Shared Function Failed(reason As String, message As String, Optional exitCode As Integer = 1) As RemoteControlAnswer
        Return Create(RemoteControlStatus.Failed, exitCode, reason, message, Nothing)
    End Function

    ''' <summary>The verb ran and the operation failed with structured diagnostic data (for example <c>blockedBy</c> on a vetoed restart).</summary>
    Public Shared Function Failed(reason As String, message As String, exitCode As Integer, dataJson As String) As RemoteControlAnswer
        Return Create(RemoteControlStatus.Failed, exitCode, reason, message, dataJson)
    End Function

    ''' <summary>The one clear payload, UTF-8 JSON. When it would pass 65536 bytes the data member is cut and truncated is
    ''' true (the size edge rule 5 leaves to the first implementation). requestId is written only when given.</summary>
    Public Function ToClearJson(Optional requestId As String = Nothing) As String
        Dim text As String = Write(requestId, includeData:=True)
        If Encoding.UTF8.GetByteCount(text) > RemoteControlLimits.PayloadMaxBytes Then text = Write(requestId, includeData:=False)
        Return text
    End Function

    Public Function ToClearBytes(Optional requestId As String = Nothing) As Byte()
        Return Encoding.UTF8.GetBytes(ToClearJson(requestId))
    End Function

    Private Function Write(requestId As String, includeData As Boolean) As String
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                writer.WriteStartObject()
                writer.WriteNumber("v", 1)
                If Not String.IsNullOrEmpty(requestId) Then writer.WriteString("requestId", requestId)
                writer.WriteString("status", RemoteControlStatuses.Token(Status))
                writer.WriteNumber("exit", ExitCode)
                If Reason IsNot Nothing Then writer.WriteString("reason", Reason)
                If Message IsNot Nothing Then writer.WriteString("message", Message)
                If DataJson IsNot Nothing Then
                    If includeData Then
                        writer.WritePropertyName("data")
                        writer.WriteRawValue(DataJson, skipInputValidation:=True)
                    End If
                End If
                If Truncated OrElse (DataJson IsNot Nothing AndAlso Not includeData) Then writer.WriteBoolean("truncated", True)
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    ''' <summary>Reads a clear answer back (the ring file stores answers in this form). False for anything that is not one.</summary>
    Public Shared Function TryParse(json As String, ByRef answer As RemoteControlAnswer) As Boolean
        answer = Nothing
        If String.IsNullOrWhiteSpace(json) Then Return False
        Try
            Using doc As JsonDocument = JsonDocument.Parse(json)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return False
                Dim statusElement As JsonElement = Nothing
                Dim exitElement As JsonElement = Nothing
                If Not root.TryGetProperty("status", statusElement) OrElse statusElement.ValueKind <> JsonValueKind.String Then Return False
                If Not root.TryGetProperty("exit", exitElement) OrElse exitElement.ValueKind <> JsonValueKind.Number Then Return False
                Dim status As RemoteControlStatus
                Dim exitCode As Integer
                If Not RemoteControlStatuses.TryParse(statusElement.GetString(), status) OrElse Not exitElement.TryGetInt32(exitCode) Then Return False
                Dim reason As String = ReadString(root, "reason")
                Dim message As String = ReadString(root, "message")
                Dim data As String = Nothing
                Dim dataElement As JsonElement = Nothing
                If root.TryGetProperty("data", dataElement) AndAlso dataElement.ValueKind = JsonValueKind.Object Then data = dataElement.GetRawText()
                Dim truncated As Boolean = False
                Dim truncatedElement As JsonElement = Nothing
                If root.TryGetProperty("truncated", truncatedElement) AndAlso truncatedElement.ValueKind = JsonValueKind.True Then truncated = True
                answer = New RemoteControlAnswer(status, exitCode, reason, message, data, truncated)
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Shared Function ReadString(root As JsonElement, name As String) As String
        Dim element As JsonElement = Nothing
        If root.TryGetProperty(name, element) AndAlso element.ValueKind = JsonValueKind.String Then Return element.GetString()
        Return Nothing
    End Function

    Private Shared Function NormalizeData(dataJson As String) As String
        If String.IsNullOrWhiteSpace(dataJson) Then Return Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(dataJson)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return Nothing
                ' Re-written compact so the stored answer, the replay and the wire carry the same bytes whatever the verb printed.
                Using stream As New MemoryStream()
                    Using writer As New Utf8JsonWriter(stream)
                        doc.RootElement.WriteTo(writer)
                    End Using
                    Return Encoding.UTF8.GetString(stream.ToArray())
                End Using
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    Public Overrides Function ToString() As String
        Return RemoteControlStatuses.Token(Status) & "/" & If(Reason, "-")
    End Function

End Class
#End If
