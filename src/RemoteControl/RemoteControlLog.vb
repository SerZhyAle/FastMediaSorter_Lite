#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

' REMOTE-CONTROL 0.6 rule 11: one log line per request that reached the target, answered or refused.
'
' The arguments are redacted the way APP-COMMANDS rule 16 and CLI-EVENT-STREAM rule 13 do it for the local command log
' (AppCommandsProfile.DescribeForLog): the NAMES of the options and a count of values - never a value, a path or a secret.
' A name is printed only when the verb's manifest entry has it; any other member the controller sent is only counted, because
' the controller chose that text. Every text that came from the wire (device id, verb) or from the directory (device name)
' is stripped of control characters and the field separator before it is written, so a request cannot forge a line.
' Nothing here goes to the server (rule 11); the sink is the product's own log.

''' <summary>The facts of one log line. Built by <see cref="RemoteControlLogWriter"/>; carries no argument value.</summary>
Public NotInheritable Class RemoteControlLogEntry

    Public ReadOnly Property Time As DateTimeOffset
    Public ReadOnly Property ControllerName As String
    Public ReadOnly Property ControllerDeviceId As String

    ''' <summary>False for a box that did not open: the device id is the frame's clear fromDeviceId, unverified (rule 11).</summary>
    Public ReadOnly Property Verified As Boolean

    Public ReadOnly Property Verb As String

    ''' <summary>The verb's risk class token, or Nothing when the verb is not a remote verb.</summary>
    Public ReadOnly Property RiskToken As String

    ''' <summary>The option names the verb has and the request carried, in the order they came.</summary>
    Public ReadOnly Property ArgNames As IReadOnlyList(Of String)

    ''' <summary>Members the verb does not have (counted, never printed).</summary>
    Public ReadOnly Property UnknownArgCount As Integer

    ''' <summary>How many values the request carried (never printed).</summary>
    Public ReadOnly Property ValueCount As Integer

    ''' <summary>The outcome: the status token, or sealed-failed.</summary>
    Public ReadOnly Property Outcome As String
    Public ReadOnly Property Reason As String
    Public ReadOnly Property ExitCode As Integer?

    Public Sub New(time As DateTimeOffset, controllerName As String, controllerDeviceId As String, verified As Boolean,
                   verb As String, riskToken As String, argNames As IEnumerable(Of String), unknownArgCount As Integer, valueCount As Integer,
                   outcome As String, reason As String, exitCode As Integer?)
        Me.Time = time
        Me.ControllerName = If(controllerName, String.Empty)
        Me.ControllerDeviceId = If(controllerDeviceId, String.Empty)
        Me.Verified = verified
        Me.Verb = If(verb, String.Empty)
        Me.RiskToken = riskToken
        Dim names As New List(Of String)()
        If argNames IsNot Nothing Then names.AddRange(argNames)
        Me.ArgNames = names.AsReadOnly()
        Me.UnknownArgCount = unknownArgCount
        Me.ValueCount = valueCount
        Me.Outcome = If(outcome, String.Empty)
        Me.Reason = reason
        Me.ExitCode = exitCode
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlLogEntry)
    End Function

End Class

''' <summary>Where the lines go (the product's own log file, or a memory list in a test).</summary>
Public Interface IRemoteControlLogSink
    Sub Append(line As String)
End Interface

''' <summary>A bounded list of lines: when full, the oldest line goes (rule 11: the person reads the last entries).</summary>
Public NotInheritable Class MemoryRemoteControlLogSink
    Implements IRemoteControlLogSink

    Private ReadOnly _lock As New Object()
    Private ReadOnly _lines As New List(Of String)()
    Private ReadOnly _capacity As Integer

    Public Sub New(Optional capacity As Integer = RemoteControlLimits.DefaultLogCapacity)
        _capacity = Math.Max(1, capacity)
    End Sub

    Public ReadOnly Property Capacity As Integer
        Get
            Return _capacity
        End Get
    End Property

    Public Sub Append(line As String) Implements IRemoteControlLogSink.Append
        If line Is Nothing Then Return
        SyncLock _lock
            _lines.Add(line)
            While _lines.Count > _capacity
                _lines.RemoveAt(0)
            End While
        End SyncLock
    End Sub

    Public ReadOnly Property Count As Integer
        Get
            SyncLock _lock
                Return _lines.Count
            End SyncLock
        End Get
    End Property

    ''' <summary>The last <paramref name="count"/> lines, oldest first.</summary>
    Public Function Tail(count As Integer) As IReadOnlyList(Of String)
        SyncLock _lock
            Dim skip As Integer = Math.Max(0, _lines.Count - Math.Max(0, count))
            Return _lines.GetRange(skip, _lines.Count - skip).AsReadOnly()
        End SyncLock
    End Function

End Class

Public Module RemoteControlLogWriter

    Private Const Separator As String = " | "
    Private Const MaxFieldLength As Integer = 64

    ''' <summary>The entry of a request that opened. <paramref name="request"/> may be Nothing (the payload did not parse) and
    ''' <paramref name="verbInfo"/> Nothing (not a remote verb). <paramref name="controllerName"/> is the name of the target's
    ''' own list, not anything the controller wrote.</summary>
    Public Function ForRequest(now As DateTimeOffset, controllerName As String, controllerDeviceId As String,
                               request As RemoteControlRequest, verbInfo As RemoteControlVerbInfo,
                               answer As RemoteControlAnswer) As RemoteControlLogEntry
        Dim known As New List(Of String)()
        Dim unknown As Integer = 0
        Dim values As Integer = 0
        If request IsNot Nothing Then
            For Each arg As RemoteControlArg In request.Args
                values += 1
                If verbInfo IsNot Nothing AndAlso verbInfo.AllowsArg(arg.Name) Then
                    known.Add(arg.Name)
                Else
                    unknown += 1
                End If
            Next
        End If
        Dim outcome As String = "?"
        Dim reason As String = Nothing
        Dim exitCode As Integer? = Nothing
        If answer IsNot Nothing Then
            outcome = RemoteControlStatuses.Token(answer.Status)
            reason = answer.Reason
            exitCode = answer.ExitCode
        End If
        Return New RemoteControlLogEntry(now, controllerName, controllerDeviceId, True,
                                         If(request Is Nothing, "-", request.Verb),
                                         If(verbInfo Is Nothing, Nothing, RemoteControlRisks.Token(verbInfo.Risk)),
                                         known, unknown, values, outcome, reason, exitCode)
    End Function

    ''' <summary>Rule 11: a box that did not open is logged as sealed-failed, with the frame's clear fromDeviceId marked
    ''' unverified.</summary>
    Public Function SealedFailed(now As DateTimeOffset, unverifiedFromDeviceId As String) As RemoteControlLogEntry
        Return New RemoteControlLogEntry(now, String.Empty, unverifiedFromDeviceId, False, "-", Nothing, Nothing, 0, 0, "sealed-failed", Nothing, Nothing)
    End Function

    ''' <summary>The one text line: time | controller | verb | class | outcome | exit | args | unknown | values.</summary>
    Public Function Describe(entry As RemoteControlLogEntry) As String
        If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
        Dim line As New StringBuilder()
        line.Append(entry.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))
        line.Append(Separator).Append("controller=")
        If entry.Verified Then
            line.Append(Clean(entry.ControllerName)).Append(" (").Append(Clean(entry.ControllerDeviceId)).Append(")")
        Else
            line.Append("unverified (").Append(Clean(entry.ControllerDeviceId)).Append(")")
        End If
        line.Append(Separator).Append("verb=").Append(Clean(entry.Verb))
        line.Append(Separator).Append("class=").Append(If(entry.RiskToken, "-"))
        line.Append(Separator).Append("outcome=").Append(Clean(entry.Outcome))
        If Not String.IsNullOrEmpty(entry.Reason) Then line.Append("/").Append(Clean(entry.Reason))
        line.Append(Separator).Append("exit=").Append(If(entry.ExitCode.HasValue, entry.ExitCode.Value.ToString(CultureInfo.InvariantCulture), "-"))
        line.Append(Separator).Append("args=")
        If entry.ArgNames.Count = 0 Then
            line.Append("-")
        Else
            Dim cleaned As New List(Of String)(entry.ArgNames.Count)
            For Each name As String In entry.ArgNames
                cleaned.Add(Clean(name))
            Next
            line.Append(String.Join(",", cleaned.ToArray()))
        End If
        line.Append(Separator).Append("unknownArgs=").Append(entry.UnknownArgCount.ToString(CultureInfo.InvariantCulture))
        line.Append(Separator).Append("values=").Append(entry.ValueCount.ToString(CultureInfo.InvariantCulture)).Append(" redacted")
        Return line.ToString()
    End Function

    Public Sub Write(sink As IRemoteControlLogSink, entry As RemoteControlLogEntry)
        If sink Is Nothing Then Return
        sink.Append(Describe(entry))
    End Sub

    ''' <summary>Strips control characters and the field separator, and cuts to 64 characters (log-line forging).</summary>
    Private Function Clean(text As String) As String
        If String.IsNullOrEmpty(text) Then Return "?"
        Dim builder As New StringBuilder(Math.Min(text.Length, MaxFieldLength))
        For Each ch As Char In text
            If builder.Length >= MaxFieldLength Then Exit For
            If Char.IsControl(ch) OrElse ch = "|"c Then
                builder.Append("_"c)
            Else
                builder.Append(ch)
            End If
        Next
        Return builder.ToString()
    End Function

End Module
#End If
