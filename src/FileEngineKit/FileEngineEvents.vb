Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.IO
Imports System.Text

''' <summary>
''' Event kinds defined by CLI-EVENT-STREAM 0.27 rule 7.
''' </summary>
Public Enum FileEngineEventKind
    Unknown = 0
    Run = 1
    [Step] = 2
    Progress = 3
    Finding = 4
    Note = 5
    Result = 6
End Enum

''' <summary>
''' Verdict vocabulary defined by CLI-EVENT-STREAM 0.27 rule 10.
''' </summary>
Public Enum FileEngineVerdict
    NotProven = 0
    Passed = 1
    Done = 2
    Failed = 3
    Stopped = 4
End Enum

''' <summary>
''' Parsed event line from a CLI-EVENT-STREAM v1 JSON Lines channel.
''' </summary>
Public NotInheritable Class FileEngineEvent

    Public Property SchemaVersion As Integer = 1
    Public Property Kind As FileEngineEventKind = FileEngineEventKind.Unknown
    Public Property KindRaw As String = ""
    Public Property Timestamp As String = ""

    ' run
    Public Property Version As String = ""
    Public Property Command As String = ""
    Public Property Target As String = ""
    Public Property RunId As String = ""
    Public Property Origin As String = ""
    Public Property Args As IReadOnlyList(Of String) = Array.Empty(Of String)()

    ' step
    Public Property StepName As String = ""
    Public Property StepDescription As String = ""

    ' progress
    Public Property DoneItems As Long
    Public Property TotalItems As Long
    Public Property DoneBytes As Long
    Public Property TotalBytes As Long
    Public Property SpeedBps As Double
    Public Property SecondsLeft As Double?

    ' progress / finding / note
    Public Property Message As String = ""

    ' finding
    Public Property FindingType As String = ""
    Public Property Reason As String = ""
    Public Property FilePath As String = ""
    Public Property Details As IReadOnlyDictionary(Of String, Object) = New ReadOnlyDictionary(Of String, Object)(New Dictionary(Of String, Object)(StringComparer.Ordinal))

    ' result
    Public Property VerdictRaw As String = ""
    Public Property Verdict As FileEngineVerdict = FileEngineVerdict.NotProven
    Public Property Numbers As IReadOnlyDictionary(Of String, Long) = New ReadOnlyDictionary(Of String, Long)(New Dictionary(Of String, Long)(StringComparer.Ordinal))
    Public Property FilesLeft As IReadOnlyList(Of String) = Array.Empty(Of String)()
    Public Property Reports As IReadOnlyList(Of String) = Array.Empty(Of String)()

    Public ReadOnly Property HasItemTotal As Boolean
        Get
            Return TotalItems > 0L
        End Get
    End Property

    Public ReadOnly Property HasByteTotal As Boolean
        Get
            Return TotalBytes > 0L
        End Get
    End Property

    ''' <summary>
    ''' Per CLI-EVENT-STREAM 0.27 rule 7 and WINDOWS-FILE-ENGINE v0.1 rule 13, a total of 0 means
    ''' unknown and renders as indeterminate motion rather than 0%.
    ''' </summary>
    Public ReadOnly Property IsIndeterminate As Boolean
        Get
            Return TotalItems <= 0L OrElse TotalBytes <= 0L
        End Get
    End Property

End Class

''' <summary>
''' Line parser for CLI-EVENT-STREAM v1 JSON Lines events.
''' </summary>
Public NotInheritable Class FileEngineEventStreamParser

    Public Const SupportedSchemaMajor As Integer = 1

    Private Sub New()
    End Sub

    Public Shared Function ParseVerdict(verdictRaw As String) As FileEngineVerdict
        If String.IsNullOrEmpty(verdictRaw) Then Return FileEngineVerdict.NotProven
        Select Case verdictRaw
            Case "Passed"
                Return FileEngineVerdict.Passed
            Case "Done"
                Return FileEngineVerdict.Done
            Case "Failed"
                Return FileEngineVerdict.Failed
            Case "Stopped"
                Return FileEngineVerdict.Stopped
            Case "Not proven"
                Return FileEngineVerdict.NotProven
            Case Else
                Return FileEngineVerdict.NotProven
        End Select
    End Function

    Public Shared Function TryParseLine(
        line As String,
        ByRef evt As FileEngineEvent,
        ByRef refusedSchemaVersion As Boolean) As Boolean

        evt = Nothing
        refusedSchemaVersion = False
        If String.IsNullOrWhiteSpace(line) Then Return False

        Dim root As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(line.Trim(), root) Then
            Return False
        End If

        Return TryParseDictionary(root, evt, refusedSchemaVersion)
    End Function

    Friend Shared Function TryParseDictionary(
        root As Dictionary(Of String, Object),
        ByRef evt As FileEngineEvent,
        ByRef refusedSchemaVersion As Boolean) As Boolean

        evt = Nothing
        refusedSchemaVersion = False
        If root Is Nothing Then Return False

        Dim schemaVersion As Integer = SupportedSchemaMajor
        Dim rawSchema As Object = Nothing
        If FileEngineJson.TryGetMember(root, "schemaVersion", rawSchema) Then
            If Not FileEngineJson.TryGetInt32(root, "schemaVersion", schemaVersion) OrElse
               schemaVersion < 1 OrElse
               schemaVersion > SupportedSchemaMajor Then
                refusedSchemaVersion = True
                Return False
            End If
        End If

        Dim kindRaw As String = FileEngineJson.GetString(root, "kind")
        Dim kind As FileEngineEventKind = ParseKind(kindRaw)
        Dim parsed As New FileEngineEvent With {
            .SchemaVersion = schemaVersion,
            .Kind = kind,
            .KindRaw = kindRaw,
            .Timestamp = FileEngineJson.GetString(root, "timestamp")
        }

        Dim data As Dictionary(Of String, Object) = FileEngineJson.GetObject(root, "data")
        If data IsNot Nothing Then
            PopulateData(parsed, data)
        End If

        evt = parsed
        Return True
    End Function

    Private Shared Function ParseKind(kindRaw As String) As FileEngineEventKind
        If String.IsNullOrEmpty(kindRaw) Then Return FileEngineEventKind.Unknown
        Select Case kindRaw
            Case "run"
                Return FileEngineEventKind.Run
            Case "step"
                Return FileEngineEventKind.[Step]
            Case "progress"
                Return FileEngineEventKind.Progress
            Case "finding"
                Return FileEngineEventKind.Finding
            Case "note"
                Return FileEngineEventKind.Note
            Case "result"
                Return FileEngineEventKind.Result
            Case Else
                Return FileEngineEventKind.Unknown
        End Select
    End Function

    Private Shared Sub PopulateData(target As FileEngineEvent, data As Dictionary(Of String, Object))
        Select Case target.Kind
            Case FileEngineEventKind.Run
                target.Version = FileEngineJson.GetString(data, "version")
                target.Command = FileEngineJson.GetString(data, "command")
                target.Target = FileEngineJson.GetString(data, "target")
                target.RunId = FileEngineJson.GetString(data, "runId")
                target.Origin = FileEngineJson.GetString(data, "origin")
                target.Args = FileEngineJson.GetStringList(data, "args").AsReadOnly()

            Case FileEngineEventKind.[Step]
                target.StepName = FileEngineJson.GetString(data, "name")
                target.StepDescription = FileEngineJson.GetString(data, "description")

            Case FileEngineEventKind.Progress
                Dim doneItems As Long
                If FileEngineJson.TryGetInt64(data, "doneItems", doneItems) Then target.DoneItems = doneItems
                Dim totalItems As Long
                If FileEngineJson.TryGetInt64(data, "totalItems", totalItems) Then target.TotalItems = totalItems
                Dim doneBytes As Long
                If FileEngineJson.TryGetInt64(data, "doneBytes", doneBytes) Then target.DoneBytes = doneBytes
                Dim totalBytes As Long
                If FileEngineJson.TryGetInt64(data, "totalBytes", totalBytes) Then target.TotalBytes = totalBytes
                Dim speed As Double
                If FileEngineJson.TryGetDouble(data, "speedBps", speed) Then target.SpeedBps = speed
                Dim secondsLeft As Double
                If FileEngineJson.TryGetDouble(data, "secondsLeft", secondsLeft) AndAlso secondsLeft >= 0.0R Then
                    target.SecondsLeft = secondsLeft
                End If
                target.Message = FileEngineJson.GetString(data, "message")

            Case FileEngineEventKind.Finding
                target.FindingType = FileEngineJson.GetString(data, "type")
                target.Message = FileEngineJson.GetString(data, "message")
                Dim detailsObj As Dictionary(Of String, Object) = FileEngineJson.GetObject(data, "details")
                If detailsObj IsNot Nothing Then
                    target.Details = New ReadOnlyDictionary(Of String, Object)(detailsObj)
                    target.Reason = FileEngineJson.GetString(detailsObj, "reason")
                    target.FilePath = FileEngineJson.GetString(detailsObj, "file")
                End If

            Case FileEngineEventKind.Note
                target.Message = FileEngineJson.GetString(data, "message")

            Case FileEngineEventKind.Result
                target.VerdictRaw = FileEngineJson.GetString(data, "verdict")
                target.Verdict = ParseVerdict(target.VerdictRaw)
                Dim numsObj As Dictionary(Of String, Object) = FileEngineJson.GetObject(data, "numbers")
                If numsObj IsNot Nothing Then
                    Dim nums As New Dictionary(Of String, Long)(StringComparer.Ordinal)
                    For Each kv As KeyValuePair(Of String, Object) In numsObj
                        Dim numVal As Long
                        If FileEngineJson.TryGetInt64(numsObj, kv.Key, numVal) Then
                            nums(kv.Key) = numVal
                        End If
                    Next
                    target.Numbers = New ReadOnlyDictionary(Of String, Long)(nums)
                End If
                target.FilesLeft = FileEngineJson.GetStringList(data, "filesLeft").AsReadOnly()
                target.Reports = FileEngineJson.GetStringList(data, "reports").AsReadOnly()

            Case Else
                target.Message = FileEngineJson.GetString(data, "message")
        End Select
    End Sub

End Class

''' <summary>
''' Byte-offset JSON Lines tailer for --events (CLI-EVENT-STREAM 0.27 rule 4).
''' Never consumes an incomplete trailing line lacking a newline terminator.
''' </summary>
Public NotInheritable Class FileEngineEventTailer

    Private Const LineFeedByte As Byte = &HA
    Private Shared ReadOnly Utf8Strict As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False, throwOnInvalidBytes:=False)

    Private ReadOnly _eventsPath As String
    Private ReadOnly _allEvents As New List(Of FileEngineEvent)()
    Private ReadOnly _findingReasons As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _byteOffset As Long
    Private _schemaDecided As Boolean
    Private _refused As Boolean

    Public Sub New(eventsPath As String)
        _eventsPath = If(eventsPath, "").Trim()
    End Sub

    Public ReadOnly Property EventsPath As String
        Get
            Return _eventsPath
        End Get
    End Property

    Public ReadOnly Property ByteOffset As Long
        Get
            Return _byteOffset
        End Get
    End Property

    Public ReadOnly Property Refused As Boolean
        Get
            Return _refused
        End Get
    End Property

    Public ReadOnly Property HasResult As Boolean
        Get
            Return ResultEvent IsNot Nothing
        End Get
    End Property

    Public Property ResultEvent As FileEngineEvent
    Public Property LastStep As FileEngineEvent
    Public Property LastProgress As FileEngineEvent
    Public Property RecordedDefect As Boolean

    Public ReadOnly Property Events As IReadOnlyList(Of FileEngineEvent)
        Get
            Return _allEvents.AsReadOnly()
        End Get
    End Property

    Public ReadOnly Property FindingReasons As IReadOnlyCollection(Of String)
        Get
            Return _findingReasons
        End Get
    End Property

    Public Function Poll(Optional onEvent As Action(Of FileEngineEvent) = Nothing) As IReadOnlyList(Of FileEngineEvent)
        Dim batch As New List(Of FileEngineEvent)()
        If _refused OrElse _eventsPath.Length = 0 Then
            Return batch.AsReadOnly()
        End If

        Dim buffer As Byte() = Nothing
        Try
            If Not File.Exists(_eventsPath) Then
                Return batch.AsReadOnly()
            End If
            Using fs As New FileStream(_eventsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                If fs.Length <= _byteOffset Then
                    Return batch.AsReadOnly()
                End If
                fs.Seek(_byteOffset, SeekOrigin.Begin)
                Dim remainingLong As Long = fs.Length - _byteOffset
                If remainingLong > Integer.MaxValue Then
                    remainingLong = Integer.MaxValue
                End If
                Dim remaining As Integer = CInt(remainingLong)
                Dim raw(remaining - 1) As Byte
                Dim totalRead As Integer = 0
                While totalRead < remaining
                    Dim readNow As Integer = fs.Read(raw, totalRead, remaining - totalRead)
                    If readNow <= 0 Then Exit While
                    totalRead += readNow
                End While
                If totalRead = 0 Then
                    Return batch.AsReadOnly()
                End If
                If totalRead = raw.Length Then
                    buffer = raw
                Else
                    ReDim Preserve raw(totalRead - 1)
                    buffer = raw
                End If
            End Using
        Catch ex As IOException
            Return batch.AsReadOnly()
        Catch ex As UnauthorizedAccessException
            Return batch.AsReadOnly()
        End Try

        Dim lastLf As Integer = Array.LastIndexOf(buffer, LineFeedByte)
        If lastLf < 0 Then
            ' Incomplete trailing line with no \n: keep _byteOffset unchanged.
            Return batch.AsReadOnly()
        End If

        Dim startPos As Integer = 0
        Dim hadBom As Boolean = False
        If _byteOffset = 0L AndAlso lastLf >= 2 AndAlso
           buffer(0) = &HEF AndAlso buffer(1) = &HBB AndAlso buffer(2) = &HBF Then
            startPos = 3
            hadBom = True
        End If

        Dim lineStart As Integer = startPos
        For i As Integer = startPos To lastLf
            If buffer(i) = LineFeedByte Then
                Dim lineLen As Integer = i - lineStart
                If lineLen > 0 AndAlso buffer(lineStart + lineLen - 1) = CByte(&HD) Then
                    lineLen -= 1
                End If
                If lineLen > 0 Then
                    Dim lineText As String = Utf8Strict.GetString(buffer, lineStart, lineLen).Trim()
                    If lineText.Length > 0 Then
                        Dim evt As FileEngineEvent = Nothing
                        Dim refusedNow As Boolean = False
                        If FileEngineEventStreamParser.TryParseLine(lineText, evt, refusedNow) Then
                            If Not _schemaDecided Then
                                _schemaDecided = True
                            End If
                            RecordEvent(evt)
                            batch.Add(evt)
                            If onEvent IsNot Nothing Then
                                onEvent(evt)
                            End If
                        ElseIf refusedNow Then
                            If Not _schemaDecided Then
                                _schemaDecided = True
                            End If
                            _refused = True
                            _byteOffset += CLng(i + 1)
                            Return batch.AsReadOnly()
                        End If
                    End If
                End If
                lineStart = i + 1
            End If
        Next

        Dim consumed As Long = CLng(lastLf + 1)
        If hadBom AndAlso consumed < 3L Then consumed = 3L
        _byteOffset += consumed
        Return batch.AsReadOnly()
    End Function

    Private Sub RecordEvent(evt As FileEngineEvent)
        _allEvents.Add(evt)
        Select Case evt.Kind
            Case FileEngineEventKind.[Step]
                LastStep = evt
            Case FileEngineEventKind.Progress
                LastProgress = evt
            Case FileEngineEventKind.Finding
                If Not String.IsNullOrWhiteSpace(evt.Reason) Then
                    _findingReasons.Add(evt.Reason.Trim())
                End If
                If String.Equals(evt.FindingType, "error", StringComparison.OrdinalIgnoreCase) AndAlso
                   IsDefectReason(evt.Reason) Then
                    RecordedDefect = True
                End If
            Case FileEngineEventKind.Result
                ResultEvent = evt
                If evt.Verdict = FileEngineVerdict.Failed Then
                    RecordedDefect = True
                End If
        End Select
    End Sub

    Private Shared Function IsDefectReason(reason As String) As Boolean
        If String.IsNullOrWhiteSpace(reason) Then Return False
        Select Case reason.Trim().ToLowerInvariant()
            Case "credential-or-tamper", "damaged", "defect", "compare-differs"
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>
    ''' Cross-checks result event, exit code, and stop-file state per CLI-EVENT-STREAM 0.27
    ''' rules 10, 11, 15 and the 2026-12-14 unified exit-code table.
    ''' </summary>
    Public Shared Function JudgeOutcome(
        exitCode As Integer?,
        resultEvent As FileEngineEvent,
        refusedSchema As Boolean,
        stopRequested As Boolean,
        Optional isRevealVerb As Boolean = False) As FileEngineVerdict

        If refusedSchema OrElse resultEvent Is Nothing OrElse Not exitCode.HasValue Then
            Return FileEngineVerdict.NotProven
        End If

        Dim code As Integer = exitCode.Value
        Dim eventVerdict As FileEngineVerdict = resultEvent.Verdict

        ' Rule 15: a defect proven before a stop outranks the stop file.
        If eventVerdict = FileEngineVerdict.Failed Then
            If code = 1 OrElse code = 20 OrElse code = 21 Then
                Return FileEngineVerdict.Failed
            End If
            Return FileEngineVerdict.NotProven
        End If

        If stopRequested Then
            If code = 16 Then Return FileEngineVerdict.Stopped
            If isRevealVerb AndAlso code = 0 AndAlso eventVerdict = FileEngineVerdict.Stopped Then
                Return FileEngineVerdict.Stopped
            End If
            If code = 1 OrElse code = 20 OrElse code = 21 Then Return FileEngineVerdict.NotProven
            If eventVerdict = FileEngineVerdict.Stopped AndAlso (code = 16 OrElse (isRevealVerb AndAlso code = 0)) Then
                Return FileEngineVerdict.Stopped
            End If
            Return FileEngineVerdict.NotProven
        End If

        Select Case eventVerdict
            Case FileEngineVerdict.Passed
                Return If(code = 0, FileEngineVerdict.Passed, FileEngineVerdict.NotProven)
            Case FileEngineVerdict.Done
                Return If(code = 0, FileEngineVerdict.Done, FileEngineVerdict.NotProven)
            Case FileEngineVerdict.Stopped
                If code = 16 OrElse (isRevealVerb AndAlso code = 0) Then
                    Return FileEngineVerdict.Stopped
                End If
                Return FileEngineVerdict.NotProven
            Case FileEngineVerdict.NotProven
                If code = 2 OrElse (code >= 10 AndAlso code <= 15) OrElse (code >= 22 AndAlso code <= 24) Then
                    Return FileEngineVerdict.NotProven
                End If
                Return FileEngineVerdict.NotProven
            Case Else
                Return FileEngineVerdict.NotProven
        End Select
    End Function

End Class
