Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.Text

''' <summary>
''' Discovers whether a FileDO capability manifest advertises a resident stdio NDJSON session
''' command strictly from families[].operations[] (never commands[] alone).
''' </summary>
Public NotInheritable Class FileEngineSessionDiscovery

    Public Const DefaultSessionOperationName As String = "engine serve"

    Private Sub New()
    End Sub

    Public Shared Function TryDiscoverSessionCommand(
        manifest As FileEngineManifest,
        ByRef commandArgv As IReadOnlyList(Of String),
        Optional candidateOperations As IEnumerable(Of String) = Nothing) As Boolean

        commandArgv = Array.Empty(Of String)()
        If manifest Is Nothing Then Return False

        Dim candidates As IEnumerable(Of String) =
            If(candidateOperations, New String() {DefaultSessionOperationName})

        For Each candidate As String In candidates
            If String.IsNullOrWhiteSpace(candidate) Then Continue For
            Dim opInfo As FileEngineOperationInfo = Nothing
            If manifest.TryGetOperation(candidate.Trim(), opInfo) AndAlso opInfo IsNot Nothing Then
                Dim parts As String() = opInfo.Name.Split(
                    New Char() {" "c, ChrW(9)},
                    StringSplitOptions.RemoveEmptyEntries)
                If parts.Length > 0 Then
                    Dim argv As New List(Of String)(parts.Length)
                    For i As Integer = 0 To parts.Length - 1
                        argv.Add(parts(i))
                    Next
                    commandArgv = argv.AsReadOnly()
                    Return True
                End If
            End If
        Next

        Return False
    End Function

    Public Shared Function SupportsResidentSession(
        manifest As FileEngineManifest,
        Optional candidateOperations As IEnumerable(Of String) = Nothing) As Boolean

        Dim argv As IReadOnlyList(Of String) = Nothing
        Return TryDiscoverSessionCommand(manifest, argv, candidateOperations)
    End Function

End Class

''' <summary>
''' Byte-level UTF-8 NDJSON line accumulator that safely handles partial/chunked reads,
''' split multi-byte UTF-8 sequences, leading UTF-8 BOM, CRLF/LF terminators, and blank lines
''' without losing lines.
''' </summary>
Public NotInheritable Class FileEngineNdjsonLineBuffer

    Public Const DefaultMaxLineBytes As Integer = 16 * 1024 * 1024

    Private Const LineFeedByte As Byte = &HA
    Private Const CarriageReturnByte As Byte = &HD
    Private Shared ReadOnly Utf8Decoder As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False, throwOnInvalidBytes:=False)

    Private ReadOnly _maxLineBytes As Integer
    Private _buffer As Byte() = Array.Empty(Of Byte)()
    Private _length As Integer
    Private _bomChecked As Boolean
    Private _overflowed As Boolean

    Public Sub New(Optional maxLineBytes As Integer = DefaultMaxLineBytes)
        _maxLineBytes = If(maxLineBytes > 0, maxLineBytes, DefaultMaxLineBytes)
    End Sub

    Public ReadOnly Property PendingByteCount As Integer
        Get
            Return _length
        End Get
    End Property

    Public ReadOnly Property HasPendingBytes As Boolean
        Get
            Return _length > 0
        End Get
    End Property

    Public ReadOnly Property Overflowed As Boolean
        Get
            Return _overflowed
        End Get
    End Property

    Public Sub Append(bytes As Byte(), offset As Integer, count As Integer)
        If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
        If offset < 0 OrElse count < 0 OrElse offset > bytes.Length - count Then
            Throw New ArgumentOutOfRangeException(NameOf(count))
        End If
        If count = 0 OrElse _overflowed Then Return

        Dim required As Long = CLng(_length) + CLng(count)
        If required > CLng(_maxLineBytes) * 2L Then
            _overflowed = True
            _length = 0
            Return
        End If

        EnsureCapacity(CInt(required))
        Buffer.BlockCopy(bytes, offset, _buffer, _length, count)
        _length += count
    End Sub

    Public Function TryDequeueLine(ByRef line As String) As Boolean
        line = ""
        If _overflowed Then Return False

        While _length > 0
            Dim lfIndex As Integer = Array.IndexOf(_buffer, LineFeedByte, 0, _length)
            If lfIndex < 0 Then
                If _length > _maxLineBytes Then
                    _overflowed = True
                    _length = 0
                End If
                Return False
            End If

            If lfIndex > _maxLineBytes Then
                _overflowed = True
                _length = 0
                Return False
            End If

            Dim startIndex As Integer = 0
            If Not _bomChecked Then
                _bomChecked = True
                If lfIndex >= 2 AndAlso
                   _buffer(0) = &HEF AndAlso
                   _buffer(1) = &HBB AndAlso
                   _buffer(2) = &HBF Then
                    startIndex = 3
                End If
            End If

            Dim rawLen As Integer = lfIndex - startIndex
            If rawLen > 0 AndAlso _buffer(lfIndex - 1) = CarriageReturnByte Then
                rawLen -= 1
            End If

            Dim decoded As String = ""
            If rawLen > 0 Then
                decoded = Utf8Decoder.GetString(_buffer, startIndex, rawLen)
            End If

            Dim consume As Integer = lfIndex + 1
            Dim remaining As Integer = _length - consume
            If remaining > 0 Then
                Buffer.BlockCopy(_buffer, consume, _buffer, 0, remaining)
            End If
            _length = remaining

            If Not String.IsNullOrWhiteSpace(decoded) Then
                line = decoded
                Return True
            End If
        End While

        Return False
    End Function

    Public Sub Clear()
        _length = 0
        _bomChecked = False
        _overflowed = False
    End Sub

    Private Sub EnsureCapacity(needed As Integer)
        If _buffer.Length >= needed Then Return
        Dim nextCap As Integer = If(_buffer.Length = 0, 4096, _buffer.Length * 2)
        If nextCap < needed Then nextCap = needed
        Array.Resize(_buffer, nextCap)
    End Sub

End Class

''' <summary>
''' Response frame kind on the Tier B resident stdio NDJSON session wire
''' (WINDOWS-FILE-ENGINE v0.1 rule 9).
''' </summary>
Public Enum FileEngineTierBFrameKind
    Unknown = 0
    [Event] = 1
    Result = 2
End Enum

''' <summary>
''' Parse outcome for one NDJSON response line.
''' </summary>
Public Enum FileEngineNdjsonParseStatus
    Ok = 0
    MalformedJson = 1
    SchemaVersionRefused = 2
    InvalidFrame = 3
End Enum

''' <summary>
''' Parsed response frame from a Tier B resident stdio NDJSON session.
''' </summary>
Public NotInheritable Class FileEngineTierBFrame
    Public Property SchemaVersion As Integer = FileEngineTierBProtocol.SupportedSchemaVersion
    Public Property Kind As FileEngineTierBFrameKind = FileEngineTierBFrameKind.Unknown
    Public Property KindRaw As String = ""
    Public Property RequestId As String = ""
    Public Property EventPayload As FileEngineEvent
    Public Property Command As String = ""
    Public Property Status As String = ""
    Public Property VerdictRaw As String = ""
    Public Property Verdict As FileEngineVerdict = FileEngineVerdict.NotProven
    Public Property ExitCode As Integer
    Public Property Reason As String = ""
    Public Property Data As IReadOnlyDictionary(Of String, Object) = New ReadOnlyDictionary(Of String, Object)(New Dictionary(Of String, Object)(StringComparer.Ordinal))

    Friend Property ResultDictionary As Dictionary(Of String, Object)
End Class

''' <summary>
''' Result of parsing and version-gating one Tier B NDJSON response line.
''' </summary>
Public NotInheritable Class FileEngineTierBFrameParseResult
    Public Property ParseStatus As FileEngineNdjsonParseStatus = FileEngineNdjsonParseStatus.MalformedJson
    Public Property Frame As FileEngineTierBFrame
    Public Property Verdict As FileEngineVerdict = FileEngineVerdict.NotProven
    Public Property DiagnosticToken As String = ""

    Public ReadOnly Property Succeeded As Boolean
        Get
            Return ParseStatus = FileEngineNdjsonParseStatus.Ok AndAlso Frame IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property RefusedSchemaVersion As Boolean
        Get
            Return ParseStatus = FileEngineNdjsonParseStatus.SchemaVersionRefused
        End Get
    End Property
End Class

''' <summary>
''' Wire serializer and strict version-gated parser for the Tier B resident stdio NDJSON session
''' (WINDOWS-FILE-ENGINE v0.1 rule 9 and section 3).
''' </summary>
Public NotInheritable Class FileEngineTierBProtocol

    Public Const SupportedSchemaVersion As Integer = 1

    Private Sub New()
    End Sub

    Public Shared Function SerializeCallFrame(
        requestId As String,
        argv As IEnumerable(Of String),
        Optional workingDir As String = "",
        Optional streamEvents As Boolean = False,
        Optional timeoutMs As Integer = 0) As String

        If String.IsNullOrWhiteSpace(requestId) Then
            Throw New ArgumentException("requestId must not be empty.", NameOf(requestId))
        End If

        Dim argList As New List(Of String)()
        If argv IsNot Nothing Then
            For Each item As String In argv
                If item IsNot Nothing Then argList.Add(item)
            Next
        End If

        Dim payload As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
            {"schemaVersion", SupportedSchemaVersion},
            {"kind", "call"},
            {"requestId", requestId},
            {"argv", argList.ToArray()},
            {"workingDir", If(workingDir, "")},
            {"streamEvents", streamEvents}
        }
        If timeoutMs > 0 Then
            payload("timeoutMs") = timeoutMs
        End If

        Return ToSingleLineJson(payload) & vbLf
    End Function

    Public Shared Function SerializeCancelFrame(requestId As String) As String
        If String.IsNullOrWhiteSpace(requestId) Then
            Throw New ArgumentException("requestId must not be empty.", NameOf(requestId))
        End If

        Dim payload As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
            {"schemaVersion", SupportedSchemaVersion},
            {"kind", "cancel"},
            {"requestId", requestId}
        }

        Return ToSingleLineJson(payload) & vbLf
    End Function

    Public Shared Function ParseResponseLine(line As String) As FileEngineTierBFrameParseResult
        If String.IsNullOrWhiteSpace(line) Then
            Return New FileEngineTierBFrameParseResult With {
                .ParseStatus = FileEngineNdjsonParseStatus.MalformedJson,
                .Verdict = FileEngineVerdict.NotProven,
                .DiagnosticToken = "empty-line"
            }
        End If

        Dim trimmed As String = line.Trim()
        Dim root As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(trimmed, root) OrElse root Is Nothing Then
            Return New FileEngineTierBFrameParseResult With {
                .ParseStatus = FileEngineNdjsonParseStatus.MalformedJson,
                .Verdict = FileEngineVerdict.NotProven,
                .DiagnosticToken = "malformed-ndjson"
            }
        End If

        ' Strict integer schemaVersion gate: missing, non-integer, <1, or >1 is refused as Not proven.
        Dim rawSchema As Object = Nothing
        If Not FileEngineJson.TryGetMember(root, "schemaVersion", rawSchema) Then
            Return New FileEngineTierBFrameParseResult With {
                .ParseStatus = FileEngineNdjsonParseStatus.SchemaVersionRefused,
                .Verdict = FileEngineVerdict.NotProven,
                .DiagnosticToken = "missing-schema-version"
            }
        End If

        Dim schemaVersion As Integer
        If Not FileEngineJson.TryGetInt32(root, "schemaVersion", schemaVersion) OrElse
           schemaVersion < 1 OrElse
           schemaVersion > SupportedSchemaVersion Then
            Return New FileEngineTierBFrameParseResult With {
                .ParseStatus = FileEngineNdjsonParseStatus.SchemaVersionRefused,
                .Verdict = FileEngineVerdict.NotProven,
                .DiagnosticToken = "unsupported-schema-version"
            }
        End If

        Dim kindRaw As String = FileEngineJson.GetString(root, "kind")
        If kindRaw.Length = 0 Then
            Return New FileEngineTierBFrameParseResult With {
                .ParseStatus = FileEngineNdjsonParseStatus.InvalidFrame,
                .Verdict = FileEngineVerdict.NotProven,
                .DiagnosticToken = "missing-frame-kind"
            }
        End If

        Dim requestId As String = FileEngineJson.GetString(root, "requestId")
        Dim frame As New FileEngineTierBFrame With {
            .SchemaVersion = schemaVersion,
            .KindRaw = kindRaw,
            .RequestId = requestId
        }

        Select Case kindRaw
            Case "event"
                frame.Kind = FileEngineTierBFrameKind.[Event]
                Dim eventDict As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "event")
                If eventDict Is Nothing Then
                    Return New FileEngineTierBFrameParseResult With {
                        .ParseStatus = FileEngineNdjsonParseStatus.InvalidFrame,
                        .Verdict = FileEngineVerdict.NotProven,
                        .DiagnosticToken = "missing-event-object"
                    }
                End If
                Dim parsedEvt As FileEngineEvent = Nothing
                Dim refusedEvtSchema As Boolean = False
                If Not FileEngineEventStreamParser.TryParseDictionary(eventDict, parsedEvt, refusedEvtSchema) Then
                    If refusedEvtSchema Then
                        Return New FileEngineTierBFrameParseResult With {
                            .ParseStatus = FileEngineNdjsonParseStatus.SchemaVersionRefused,
                            .Verdict = FileEngineVerdict.NotProven,
                            .DiagnosticToken = "unsupported-event-schema-version"
                        }
                    End If
                    Return New FileEngineTierBFrameParseResult With {
                        .ParseStatus = FileEngineNdjsonParseStatus.InvalidFrame,
                        .Verdict = FileEngineVerdict.NotProven,
                        .DiagnosticToken = "invalid-event-object"
                    }
                End If
                frame.EventPayload = parsedEvt
                Return New FileEngineTierBFrameParseResult With {
                    .ParseStatus = FileEngineNdjsonParseStatus.Ok,
                    .Frame = frame,
                    .Verdict = parsedEvt.Verdict,
                    .DiagnosticToken = "ok"
                }

            Case "result"
                frame.Kind = FileEngineTierBFrameKind.Result
                Dim exitCode As Integer
                Dim hasExitCode As Boolean = FileEngineJson.TryGetInt32(root, "exitCode", exitCode)
                Dim status As String = FileEngineJson.GetString(root, "status")
                Dim verdictRaw As String = FileEngineJson.GetString(root, "verdict")
                If Not hasExitCode OrElse status.Length = 0 OrElse verdictRaw.Length = 0 Then
                    Return New FileEngineTierBFrameParseResult With {
                        .ParseStatus = FileEngineNdjsonParseStatus.InvalidFrame,
                        .Verdict = FileEngineVerdict.NotProven,
                        .DiagnosticToken = "invalid-result-frame"
                    }
                End If
                frame.ExitCode = exitCode
                frame.Command = FileEngineJson.GetString(root, "command")
                frame.Status = status
                frame.VerdictRaw = verdictRaw
                frame.Verdict = FileEngineEventStreamParser.ParseVerdict(verdictRaw)
                frame.Reason = FileEngineJson.GetString(root, "reason")
                Dim dataObj As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "data")
                If dataObj IsNot Nothing Then
                    frame.Data = New ReadOnlyDictionary(Of String, Object)(dataObj)
                End If
                frame.ResultDictionary = root
                Return New FileEngineTierBFrameParseResult With {
                    .ParseStatus = FileEngineNdjsonParseStatus.Ok,
                    .Frame = frame,
                    .Verdict = frame.Verdict,
                    .DiagnosticToken = "ok"
                }

            Case Else
                ' Forward compatibility: ignore unknown outer frame kinds when schemaVersion matches.
                frame.Kind = FileEngineTierBFrameKind.Unknown
                Return New FileEngineTierBFrameParseResult With {
                    .ParseStatus = FileEngineNdjsonParseStatus.Ok,
                    .Frame = frame,
                    .Verdict = FileEngineVerdict.NotProven,
                    .DiagnosticToken = "ignored-frame-kind"
                }
        End Select
    End Function

    Private Shared Function ToSingleLineJson(payload As Dictionary(Of String, Object)) As String
        Dim raw As String = FileEngineJson.Serialize(payload)
        If raw.IndexOf(ChrW(10)) >= 0 OrElse raw.IndexOf(ChrW(13)) >= 0 Then
            raw = raw.Replace(vbCr, "\r").Replace(vbLf, "\n")
        End If
        Return raw
    End Function

End Class
