#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-1512: REMOTE-CONTROL 0.38 rule 38 / DEVICE-EXCHANGE 1.54 item JU shared typed controller client helper
' for direct peer-to-peer SFTP copy commanded by a third device (consumed by filedo:FILEDO-1929 and FMS Share Manager).
'
' Everything in src\RemoteControl is PURE: no registry, no DPAPI, no file or network I/O, no UI string, no WinForms.
' Multi-targets net48;net8.0-windows;net10.0-windows inside Sza.ExchangeKit.Core.

''' <summary>Wire constants and bounds of REMOTE-CONTROL 0.38 rule 38.</summary>
Public Module RemoteControlPeerCopyLimits

    Public Const DirectionPull As String = "pull"
    Public Const DirectionPush As String = "push"
    Public Const CollisionRename As String = "rename"
    Public Const TransportDirect As String = "direct"

    Public Const JobIdMinLength As Integer = 1
    Public Const JobIdMaxLength As Integer = 64

    Public Const ItemsMinCount As Integer = 1
    Public Const ItemsMaxCount As Integer = 256
    Public Const ItemNameMinBytes As Integer = 1
    Public Const ItemNameMaxBytes As Integer = 255
    Public Const MaxResourceIdLength As Integer = 256

    Public Const ConnectTimeoutMinSeconds As Integer = 3
    Public Const ConnectTimeoutMaxSeconds As Integer = 30
    Public Const ConnectTimeoutDefaultSeconds As Integer = 10

    Public Const PageLimitMin As Integer = 0
    Public Const PageLimitMax As Integer = 100
    Public Const PageLimitDefault As Integer = 50

    Public Const MaxConcurrentJobs As Integer = 4
    Public Const MinTerminalRingEntries As Integer = 16
    Public Const TerminalRetentionMinutes As Integer = 10
    Public Const IdleTimeoutMinutes As Integer = 5

End Module

''' <summary>Lifecycle state reported by <c>share peer-copy-start</c> and <c>share peer-copy-status</c>.</summary>
Public Enum RemoteControlPeerCopyState
    Unknown = 0
    Running = 1
    Done = 2
    [Partial] = 3
    Failed = 4
    Cancelled = 5
End Enum

Public Module RemoteControlPeerCopyStates

    Public Function Token(state As RemoteControlPeerCopyState) As String
        Select Case state
            Case RemoteControlPeerCopyState.Running : Return "running"
            Case RemoteControlPeerCopyState.Done : Return "done"
            Case RemoteControlPeerCopyState.[Partial] : Return "partial"
            Case RemoteControlPeerCopyState.Failed : Return "failed"
            Case RemoteControlPeerCopyState.Cancelled : Return "cancelled"
            Case Else : Return String.Empty
        End Select
    End Function

    Public Function TryParse(token As String, ByRef state As RemoteControlPeerCopyState) As Boolean
        Select Case If(token, String.Empty)
            Case "running"
                state = RemoteControlPeerCopyState.Running
                Return True
            Case "done"
                state = RemoteControlPeerCopyState.Done
                Return True
            Case "partial"
                state = RemoteControlPeerCopyState.[Partial]
                Return True
            Case "failed"
                state = RemoteControlPeerCopyState.Failed
                Return True
            Case "cancelled"
                state = RemoteControlPeerCopyState.Cancelled
                Return True
            Case Else
                state = RemoteControlPeerCopyState.Unknown
                Return False
        End Select
    End Function

    Public Function IsTerminal(state As RemoteControlPeerCopyState) As Boolean
        Return state = RemoteControlPeerCopyState.Done OrElse
               state = RemoteControlPeerCopyState.[Partial] OrElse
               state = RemoteControlPeerCopyState.Failed OrElse
               state = RemoteControlPeerCopyState.Cancelled
    End Function

End Module

''' <summary>Controller action derived from a peer-copy refusal or failure (REMOTE-CONTROL 0.38 rule 38).</summary>
Public Enum RemoteControlPeerCopyFallbackAction
    None = 0
    TryPushThenFallback = 1
    FallbackToRelayed = 2
    FallbackUnverifiedOnly = 3
    SecurityRefusal = 4
    SurfaceError = 5
End Enum

''' <summary>Classified fallback decision for a peer-copy start or status outcome.</summary>
Public NotInheritable Class RemoteControlPeerCopyFallback

    Public ReadOnly Property Action As RemoteControlPeerCopyFallbackAction
    Public ReadOnly Property Reason As String

    Public ReadOnly Property CanFallbackToRelayed As Boolean
        Get
            Return Action = RemoteControlPeerCopyFallbackAction.FallbackToRelayed OrElse
                   Action = RemoteControlPeerCopyFallbackAction.TryPushThenFallback OrElse
                   Action = RemoteControlPeerCopyFallbackAction.FallbackUnverifiedOnly
        End Get
    End Property

    Public ReadOnly Property ShouldTryPush As Boolean
        Get
            Return Action = RemoteControlPeerCopyFallbackAction.TryPushThenFallback
        End Get
    End Property

    Public ReadOnly Property IsSecurityRefusal As Boolean
        Get
            Return Action = RemoteControlPeerCopyFallbackAction.SecurityRefusal
        End Get
    End Property

    Public ReadOnly Property HasPartialProgress As Boolean
        Get
            Return Action = RemoteControlPeerCopyFallbackAction.FallbackUnverifiedOnly
        End Get
    End Property

    Public Sub New(action As RemoteControlPeerCopyFallbackAction, Optional reason As String = Nothing)
        Me.Action = action
        Me.Reason = If(reason, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyFallback)
    End Function

End Class

''' <summary>Strict argument validation matching REMOTE-CONTROL 0.38 rule 38.</summary>
Public Module RemoteControlPeerCopyValidation

    Public Function IsValidJobId(jobId As String) As Boolean
        If String.IsNullOrEmpty(jobId) Then Return False
        If jobId.Length < RemoteControlPeerCopyLimits.JobIdMinLength OrElse jobId.Length > RemoteControlPeerCopyLimits.JobIdMaxLength Then Return False
        For Each ch As Char In jobId
            Dim ok As Boolean = (ch >= "A"c AndAlso ch <= "Z"c) OrElse
                                (ch >= "a"c AndAlso ch <= "z"c) OrElse
                                (ch >= "0"c AndAlso ch <= "9"c) OrElse
                                ch = "_"c OrElse ch = "-"c
            If Not ok Then Return False
        Next
        Return True
    End Function

    Public Function IsValidDirection(direction As String) As Boolean
        Return String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal) OrElse
               String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPush, StringComparison.Ordinal)
    End Function

    Public Function IsValidCollision(collision As String) As Boolean
        Return String.Equals(collision, RemoteControlPeerCopyLimits.CollisionRename, StringComparison.Ordinal)
    End Function

    Public Function IsValidResourceId(resourceId As String) As Boolean
        If String.IsNullOrWhiteSpace(resourceId) Then Return False
        If resourceId.Length > RemoteControlPeerCopyLimits.MaxResourceIdLength Then Return False
        For Each ch As Char In resourceId
            If Char.IsControl(ch) Then Return False
        Next
        Return True
    End Function

    Public Function IsValidRelativePath(path As String) As Boolean
        If String.IsNullOrEmpty(path) Then Return True
        If path(0) = "/"c OrElse path(path.Length - 1) = "/"c Then Return False
        If path.IndexOf("\"c) >= 0 Then Return False
        For Each ch As Char In path
            If Char.IsControl(ch) Then Return False
        Next
        Dim segments As String() = path.Split("/"c)
        For Each segment As String In segments
            If Not IsSafeSegment(segment) Then Return False
        Next
        Return True
    End Function

    Public Function IsValidItemName(name As String) As Boolean
        If Not IsSafeSegment(name) Then Return False
        Dim byteCount As Integer = Encoding.UTF8.GetByteCount(name)
        Return byteCount >= RemoteControlPeerCopyLimits.ItemNameMinBytes AndAlso byteCount <= RemoteControlPeerCopyLimits.ItemNameMaxBytes
    End Function

    Private Function IsSafeSegment(segment As String) As Boolean
        If String.IsNullOrEmpty(segment) Then Return False
        If String.Equals(segment, ".", StringComparison.Ordinal) OrElse String.Equals(segment, "..", StringComparison.Ordinal) Then Return False
        Dim lastChar As Char = segment(segment.Length - 1)
        If lastChar = "."c OrElse lastChar = " "c Then Return False
        If segment.TrimEnd("."c, " "c).Length = 0 Then Return False
        For Each ch As Char In segment
            If ch = "/"c OrElse ch = "\"c OrElse ch = ":"c OrElse Char.IsControl(ch) Then Return False
        Next
        Return True
    End Function

    Public Function IsValidConnectTimeoutSeconds(seconds As Integer) As Boolean
        Return seconds >= RemoteControlPeerCopyLimits.ConnectTimeoutMinSeconds AndAlso
               seconds <= RemoteControlPeerCopyLimits.ConnectTimeoutMaxSeconds
    End Function

    Friend Function IsValidPageLimit(limit As Integer) As Boolean
        Return limit >= RemoteControlPeerCopyLimits.PageLimitMin AndAlso
               limit <= RemoteControlPeerCopyLimits.PageLimitMax
    End Function

    Friend Function JsonOf(write As Action(Of Utf8JsonWriter)) As String
        Using stream As New MemoryStream()
            Using writer As New Utf8JsonWriter(stream)
                write.Invoke(writer)
            End Using
            Return Encoding.UTF8.GetString(stream.ToArray())
        End Using
    End Function

    Friend Function StringJson(value As String) As String
        Return JsonOf(Sub(writer) writer.WriteStringValue(If(value, String.Empty)))
    End Function

    Friend Function StringArrayJson(values As IReadOnlyList(Of String)) As String
        Return JsonOf(Sub(writer)
                          writer.WriteStartArray()
                          If values IsNot Nothing Then
                              For Each item As String In values
                                  writer.WriteStringValue(item)
                              Next
                          End If
                          writer.WriteEndArray()
                      End Sub)
    End Function

    Friend Function ArgsToObjectJson(args As IReadOnlyList(Of RemoteControlArg)) As String
        Return JsonOf(Sub(writer)
                          writer.WriteStartObject()
                          If args IsNot Nothing Then
                              For Each arg As RemoteControlArg In args
                                  writer.WritePropertyName(arg.Name)
                                  writer.WriteRawValue(arg.RawJson, skipInputValidation:=True)
                              Next
                          End If
                          writer.WriteEndObject()
                      End Sub)
    End Function

End Module

''' <summary>Typed request model for <c>share peer-copy-start</c> (REMOTE-CONTROL 0.38 rule 38).</summary>
Public NotInheritable Class RemoteControlPeerCopyStartRequest

    Public ReadOnly Property JobId As String
    Public ReadOnly Property Direction As String
    Public ReadOnly Property SourceResourceId As String
    Public ReadOnly Property SourcePath As String
    Public ReadOnly Property DestinationResourceId As String
    Public ReadOnly Property DestinationPath As String
    Public ReadOnly Property Items As IReadOnlyList(Of String)
    Public ReadOnly Property Collision As String
    Public ReadOnly Property ConnectTimeoutSeconds As Integer

    Public Sub New(jobId As String,
                   sourceResourceId As String,
                   destinationResourceId As String,
                   items As IEnumerable(Of String),
                   Optional direction As String = RemoteControlPeerCopyLimits.DirectionPull,
                   Optional sourcePath As String = "",
                   Optional destinationPath As String = "",
                   Optional collision As String = RemoteControlPeerCopyLimits.CollisionRename,
                   Optional connectTimeoutSeconds As Integer = RemoteControlPeerCopyLimits.ConnectTimeoutDefaultSeconds)
        Me.JobId = If(jobId, String.Empty)
        Me.Direction = If(direction, String.Empty)
        Me.SourceResourceId = If(sourceResourceId, String.Empty)
        Me.SourcePath = If(sourcePath, String.Empty)
        Me.DestinationResourceId = If(destinationResourceId, String.Empty)
        Me.DestinationPath = If(destinationPath, String.Empty)
        Dim list As New List(Of String)()
        If items IsNot Nothing Then
            For Each item As String In items
                list.Add(item)
            Next
        End If
        Me.Items = list.AsReadOnly()
        Me.Collision = If(collision, String.Empty)
        Me.ConnectTimeoutSeconds = connectTimeoutSeconds
    End Sub

    Public Function Validate(ByRef invalidField As String) As Boolean
        invalidField = Nothing
        If Not RemoteControlPeerCopyValidation.IsValidJobId(JobId) Then
            invalidField = "job-id"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidDirection(Direction) Then
            invalidField = "direction"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidResourceId(SourceResourceId) Then
            invalidField = "src-resource"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidRelativePath(SourcePath) Then
            invalidField = "src-path"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidResourceId(DestinationResourceId) Then
            invalidField = "dst-resource"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidRelativePath(DestinationPath) Then
            invalidField = "dst-path"
            Return False
        End If
        If Items.Count < RemoteControlPeerCopyLimits.ItemsMinCount OrElse Items.Count > RemoteControlPeerCopyLimits.ItemsMaxCount Then
            invalidField = "items"
            Return False
        End If
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each item As String In Items
            If Not RemoteControlPeerCopyValidation.IsValidItemName(item) OrElse Not seen.Add(item) Then
                invalidField = "items"
                Return False
            End If
        Next
        If Not RemoteControlPeerCopyValidation.IsValidCollision(Collision) Then
            invalidField = "collision"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidConnectTimeoutSeconds(ConnectTimeoutSeconds) Then
            invalidField = "connect-timeout-seconds"
            Return False
        End If
        If Encoding.UTF8.GetByteCount(ToArgsJson()) > RemoteControlLimits.PayloadMaxBytes Then
            invalidField = "items"
            Return False
        End If
        Return True
    End Function

    Public Function WithDirection(direction As String) As RemoteControlPeerCopyStartRequest
        Return New RemoteControlPeerCopyStartRequest(
            JobId, SourceResourceId, DestinationResourceId, Items, direction,
            SourcePath, DestinationPath, Collision, ConnectTimeoutSeconds)
    End Function

    Public Function ToArgs() As IReadOnlyList(Of RemoteControlArg)
        Dim args As New List(Of RemoteControlArg) From {
            New RemoteControlArg("job-id", RemoteControlPeerCopyValidation.StringJson(JobId)),
            New RemoteControlArg("direction", RemoteControlPeerCopyValidation.StringJson(Direction)),
            New RemoteControlArg("src-resource", RemoteControlPeerCopyValidation.StringJson(SourceResourceId)),
            New RemoteControlArg("src-path", RemoteControlPeerCopyValidation.StringJson(SourcePath)),
            New RemoteControlArg("dst-resource", RemoteControlPeerCopyValidation.StringJson(DestinationResourceId)),
            New RemoteControlArg("dst-path", RemoteControlPeerCopyValidation.StringJson(DestinationPath)),
            New RemoteControlArg("items", RemoteControlPeerCopyValidation.StringArrayJson(Items)),
            New RemoteControlArg("collision", RemoteControlPeerCopyValidation.StringJson(Collision)),
            New RemoteControlArg("connect-timeout-seconds", ConnectTimeoutSeconds.ToString(CultureInfo.InvariantCulture))
        }
        Return args.AsReadOnly()
    End Function

    Public Function ToArgsJson() As String
        Return RemoteControlPeerCopyValidation.ArgsToObjectJson(ToArgs())
    End Function

    Public Function ToAsk(target As RemoteControlTargetDevice, requestId As String, issuedAt As DateTimeOffset,
                          Optional ttlSeconds As Integer = RemoteControlLimits.TtlDefaultSeconds,
                          Optional verbTimeoutMs As Integer = 0) As RemoteControlAsk
        Return New RemoteControlAsk(target, RemoteControlPeerCopyVerbs.Start, ToArgs(), requestId, issuedAt,
                                    ttlSeconds, verbTimeoutMs, False, 0)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyStartRequest)
    End Function

End Class

''' <summary>Typed request model for <c>share peer-copy-status</c> (REMOTE-CONTROL 0.38 rule 38).</summary>
Public NotInheritable Class RemoteControlPeerCopyStatusRequest

    Public ReadOnly Property JobId As String
    Public ReadOnly Property ItemOffset As Integer
    Public ReadOnly Property ItemLimit As Integer
    Public ReadOnly Property FailureOffset As Integer
    Public ReadOnly Property FailureLimit As Integer

    Public Sub New(jobId As String,
                   Optional itemOffset As Integer = 0,
                   Optional itemLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault,
                   Optional failureOffset As Integer = 0,
                   Optional failureLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault)
        Me.JobId = If(jobId, String.Empty)
        Me.ItemOffset = itemOffset
        Me.ItemLimit = itemLimit
        Me.FailureOffset = failureOffset
        Me.FailureLimit = failureLimit
    End Sub

    Public Function Validate(ByRef invalidField As String) As Boolean
        invalidField = Nothing
        If Not RemoteControlPeerCopyValidation.IsValidJobId(JobId) Then
            invalidField = "job-id"
            Return False
        End If
        If ItemOffset < 0 Then
            invalidField = "item-offset"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidPageLimit(ItemLimit) Then
            invalidField = "item-limit"
            Return False
        End If
        If FailureOffset < 0 Then
            invalidField = "failure-offset"
            Return False
        End If
        If Not RemoteControlPeerCopyValidation.IsValidPageLimit(FailureLimit) Then
            invalidField = "failure-limit"
            Return False
        End If
        Return True
    End Function

    Public Function ToArgs() As IReadOnlyList(Of RemoteControlArg)
        Dim args As New List(Of RemoteControlArg) From {
            New RemoteControlArg("job-id", RemoteControlPeerCopyValidation.StringJson(JobId)),
            New RemoteControlArg("item-offset", ItemOffset.ToString(CultureInfo.InvariantCulture)),
            New RemoteControlArg("item-limit", ItemLimit.ToString(CultureInfo.InvariantCulture)),
            New RemoteControlArg("failure-offset", FailureOffset.ToString(CultureInfo.InvariantCulture)),
            New RemoteControlArg("failure-limit", FailureLimit.ToString(CultureInfo.InvariantCulture))
        }
        Return args.AsReadOnly()
    End Function

    Public Function ToArgsJson() As String
        Return RemoteControlPeerCopyValidation.ArgsToObjectJson(ToArgs())
    End Function

    Public Function ToAsk(target As RemoteControlTargetDevice, requestId As String, issuedAt As DateTimeOffset,
                          Optional ttlSeconds As Integer = RemoteControlLimits.TtlDefaultSeconds,
                          Optional verbTimeoutMs As Integer = 0) As RemoteControlAsk
        Return New RemoteControlAsk(target, RemoteControlPeerCopyVerbs.Status, ToArgs(), requestId, issuedAt,
                                    ttlSeconds, verbTimeoutMs, False, 0)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyStatusRequest)
    End Function

End Class

''' <summary>Typed request model for <c>share peer-copy-cancel</c> (REMOTE-CONTROL 0.38 rule 38).</summary>
Public NotInheritable Class RemoteControlPeerCopyCancelRequest

    Public ReadOnly Property JobId As String

    Public Sub New(jobId As String)
        Me.JobId = If(jobId, String.Empty)
    End Sub

    Public Function Validate(ByRef invalidField As String) As Boolean
        invalidField = Nothing
        If Not RemoteControlPeerCopyValidation.IsValidJobId(JobId) Then
            invalidField = "job-id"
            Return False
        End If
        Return True
    End Function

    Public Function ToArgs() As IReadOnlyList(Of RemoteControlArg)
        Dim args As New List(Of RemoteControlArg) From {
            New RemoteControlArg("job-id", RemoteControlPeerCopyValidation.StringJson(JobId))
        }
        Return args.AsReadOnly()
    End Function

    Public Function ToArgsJson() As String
        Return RemoteControlPeerCopyValidation.ArgsToObjectJson(ToArgs())
    End Function

    Public Function ToAsk(target As RemoteControlTargetDevice, requestId As String, issuedAt As DateTimeOffset,
                          Optional ttlSeconds As Integer = RemoteControlLimits.TtlDefaultSeconds,
                          Optional verbTimeoutMs As Integer = 0) As RemoteControlAsk
        Return New RemoteControlAsk(target, RemoteControlPeerCopyVerbs.Cancel, ToArgs(), requestId, issuedAt,
                                    ttlSeconds, verbTimeoutMs, False, 0)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyCancelRequest)
    End Function

End Class

''' <summary>One top-level item reported in <c>completedItems[]</c> of <c>share peer-copy-status</c>.</summary>
Public NotInheritable Class RemoteControlPeerCopyCompletedItem

    Public ReadOnly Property Name As String
    Public ReadOnly Property TargetName As String
    Public ReadOnly Property Files As Long
    Public ReadOnly Property Bytes As Long
    Public ReadOnly Property Verified As Boolean

    Public Sub New(name As String, targetName As String, files As Long, bytes As Long, verified As Boolean)
        Me.Name = If(name, String.Empty)
        Me.TargetName = If(targetName, String.Empty)
        Me.Files = files
        Me.Bytes = bytes
        Me.Verified = verified
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyCompletedItem)
    End Function

End Class

''' <summary>One failure entry reported in <c>failures[]</c> of <c>share peer-copy-status</c>.</summary>
Public NotInheritable Class RemoteControlPeerCopyFailure

    Public ReadOnly Property Item As String
    Public ReadOnly Property Path As String
    Public ReadOnly Property Reason As String

    Public Sub New(item As String, path As String, reason As String)
        Me.Item = If(item, String.Empty)
        Me.Path = If(path, String.Empty)
        Me.Reason = If(reason, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyFailure)
    End Function

End Class

''' <summary>Typed result of <c>share peer-copy-start</c> (including optional single push retry metadata).</summary>
Public NotInheritable Class RemoteControlPeerCopyStartResult

    Public ReadOnly Property Accepted As Boolean
    Public ReadOnly Property JobId As String
    Public ReadOnly Property State As RemoteControlPeerCopyState
    Public ReadOnly Property Direction As String
    Public ReadOnly Property Transport As String
    Public ReadOnly Property ExecutorDeviceId As String
    Public ReadOnly Property UsedPushFallback As Boolean
    Public ReadOnly Property Status As RemoteControlStatus
    Public ReadOnly Property ExitCode As Integer
    Public ReadOnly Property Reason As String
    Public ReadOnly Property Fallback As RemoteControlPeerCopyFallback
    Public ReadOnly Property Answer As RemoteControlAnswer

    Public Sub New(accepted As Boolean, jobId As String, state As RemoteControlPeerCopyState, direction As String,
                   transport As String, executorDeviceId As String, usedPushFallback As Boolean,
                   status As RemoteControlStatus, exitCode As Integer, reason As String,
                   fallback As RemoteControlPeerCopyFallback, answer As RemoteControlAnswer)
        Me.Accepted = accepted
        Me.JobId = If(jobId, String.Empty)
        Me.State = state
        Me.Direction = If(direction, String.Empty)
        Me.Transport = If(transport, String.Empty)
        Me.ExecutorDeviceId = If(executorDeviceId, String.Empty)
        Me.UsedPushFallback = usedPushFallback
        Me.Status = status
        Me.ExitCode = exitCode
        Me.Reason = If(reason, String.Empty)
        Me.Fallback = If(fallback, New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.None))
        Me.Answer = answer
    End Sub

    Public Shared Function FromAnswer(answer As RemoteControlAnswer,
                                      executorDeviceId As String,
                                      requestedDirection As String,
                                      sourceAdvertisesPush As Boolean,
                                      Optional usedPushFallback As Boolean = False) As RemoteControlPeerCopyStartResult
        If answer Is Nothing Then
            Dim fb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
                RemoteControlStatus.Failed, RemoteControlTimeoutAnswer.Reason, requestedDirection, sourceAdvertisesPush, 0, False)
            Return New RemoteControlPeerCopyStartResult(False, String.Empty, RemoteControlPeerCopyState.Unknown,
                                                        requestedDirection, String.Empty, executorDeviceId, usedPushFallback,
                                                        RemoteControlStatus.Failed, 2, RemoteControlTimeoutAnswer.Reason, fb, Nothing)
        End If
        If answer.Status = RemoteControlStatus.Accepted OrElse answer.Status = RemoteControlStatus.Done Then
            Dim jobId As String = String.Empty
            Dim state As RemoteControlPeerCopyState = RemoteControlPeerCopyState.Running
            Dim direction As String = If(requestedDirection, String.Empty)
            Dim transport As String = RemoteControlPeerCopyLimits.TransportDirect
            If Not String.IsNullOrEmpty(answer.DataJson) Then
                Try
                    Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
                        Dim root As JsonElement = doc.RootElement
                        If root.ValueKind = JsonValueKind.Object Then
                            jobId = PeerCopyJson.ReadString(root, "jobId")
                            Dim stateToken As String = PeerCopyJson.ReadString(root, "state")
                            If stateToken.Length > 0 Then RemoteControlPeerCopyStates.TryParse(stateToken, state)
                            Dim dirToken As String = PeerCopyJson.ReadString(root, "direction")
                            If dirToken.Length > 0 Then direction = dirToken
                            Dim transportToken As String = PeerCopyJson.ReadString(root, "transport")
                            If transportToken.Length > 0 Then transport = transportToken
                        End If
                    End Using
                Catch ex As JsonException
                End Try
            End If
            Return New RemoteControlPeerCopyStartResult(True, jobId, state, direction, transport, executorDeviceId, usedPushFallback,
                                                        answer.Status, answer.ExitCode, If(answer.Reason, String.Empty),
                                                        New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.None), answer)
        End If
        Dim reason As String = If(answer.Reason, String.Empty)
        Dim fallback As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            answer.Status, reason, requestedDirection, sourceAdvertisesPush, 0, False)
        Return New RemoteControlPeerCopyStartResult(False, String.Empty, RemoteControlPeerCopyState.Unknown,
                                                    requestedDirection, String.Empty, executorDeviceId, usedPushFallback,
                                                    answer.Status, answer.ExitCode, reason, fallback, answer)
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyStartResult)
    End Function

End Class

''' <summary>One file in transfer as reported by the <c>currentFiles[]</c> member of <c>share peer-copy-status</c>.</summary>
Public NotInheritable Class RemoteControlPeerCopyCurrentFile

    Public ReadOnly Property Path As String
    Public ReadOnly Property BytesDone As Long
    Public ReadOnly Property BytesTotal As Long

    Public Sub New(path As String, bytesDone As Long, bytesTotal As Long)
        Me.Path = If(path, String.Empty)
        Me.BytesDone = bytesDone
        Me.BytesTotal = bytesTotal
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyCurrentFile)
    End Function

End Class

''' <summary>Typed result of <c>share peer-copy-status</c> (single page or merged paginated collection).</summary>
Public NotInheritable Class RemoteControlPeerCopyStatusResult

    Public ReadOnly Property Succeeded As Boolean
    Public ReadOnly Property Status As RemoteControlStatus
    Public ReadOnly Property ExitCode As Integer
    Public ReadOnly Property Reason As String
    Public ReadOnly Property JobId As String
    Public ReadOnly Property State As RemoteControlPeerCopyState
    Public ReadOnly Property StateToken As String
    Public ReadOnly Property Direction As String
    Public ReadOnly Property Transport As String
    Public ReadOnly Property FilesDone As Long
    Public ReadOnly Property FilesTotal As Long
    Public ReadOnly Property BytesDone As Long
    Public ReadOnly Property BytesTotal As Long
    Public ReadOnly Property CurrentFile As String
    Public ReadOnly Property CompletedCount As Long
    Public ReadOnly Property FailedCount As Long
    Public ReadOnly Property CompletedItems As IReadOnlyList(Of RemoteControlPeerCopyCompletedItem)
    Public ReadOnly Property MoreCompleted As Boolean
    Public ReadOnly Property Failures As IReadOnlyList(Of RemoteControlPeerCopyFailure)
    Public ReadOnly Property MoreFailures As Boolean
    Public ReadOnly Property JobReason As String
    Public ReadOnly Property UpdatedAt As String
    Public ReadOnly Property DoneAt As String
    Public ReadOnly Property Fallback As RemoteControlPeerCopyFallback

    Private _currentFiles As IReadOnlyList(Of RemoteControlPeerCopyCurrentFile) = Array.Empty(Of RemoteControlPeerCopyCurrentFile)()
    Private _reportsCurrentFiles As Boolean

    ''' <summary>Files in transfer with their own bytes; empty when none or when the executor did not report them.</summary>
    Public ReadOnly Property CurrentFiles As IReadOnlyList(Of RemoteControlPeerCopyCurrentFile)
        Get
            Return _currentFiles
        End Get
    End Property

    ''' <summary>False when the answer has no <c>currentFiles[]</c> member; fall back to <see cref="CurrentFile"/>.</summary>
    Public ReadOnly Property ReportsCurrentFiles As Boolean
        Get
            Return _reportsCurrentFiles
        End Get
    End Property

    Friend Function CarryCurrentFiles(target As RemoteControlPeerCopyStatusResult) As RemoteControlPeerCopyStatusResult
        target._currentFiles = _currentFiles
        target._reportsCurrentFiles = _reportsCurrentFiles
        Return target
    End Function

    Public ReadOnly Property IsTerminal As Boolean
        Get
            Return RemoteControlPeerCopyStates.IsTerminal(State)
        End Get
    End Property

    Public Sub New(succeeded As Boolean, status As RemoteControlStatus, exitCode As Integer, reason As String,
                   jobId As String, state As RemoteControlPeerCopyState, stateToken As String,
                   direction As String, transport As String,
                   filesDone As Long, filesTotal As Long, bytesDone As Long, bytesTotal As Long,
                   currentFile As String, completedCount As Long, failedCount As Long,
                   completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem), moreCompleted As Boolean,
                   failures As IEnumerable(Of RemoteControlPeerCopyFailure), moreFailures As Boolean,
                   jobReason As String, updatedAt As String, doneAt As String,
                   Optional fallback As RemoteControlPeerCopyFallback = Nothing)
        Me.Succeeded = succeeded
        Me.Status = status
        Me.ExitCode = exitCode
        Me.Reason = If(reason, String.Empty)
        Me.JobId = If(jobId, String.Empty)
        Me.State = state
        Me.StateToken = If(stateToken, String.Empty)
        Me.Direction = If(direction, String.Empty)
        Me.Transport = If(transport, String.Empty)
        Me.FilesDone = filesDone
        Me.FilesTotal = filesTotal
        Me.BytesDone = bytesDone
        Me.BytesTotal = bytesTotal
        Me.CurrentFile = If(currentFile, String.Empty)
        Me.CompletedCount = completedCount
        Me.FailedCount = failedCount
        Dim itemList As New List(Of RemoteControlPeerCopyCompletedItem)()
        If completedItems IsNot Nothing Then itemList.AddRange(completedItems)
        Me.CompletedItems = itemList.AsReadOnly()
        Me.MoreCompleted = moreCompleted
        Dim failList As New List(Of RemoteControlPeerCopyFailure)()
        If failures IsNot Nothing Then failList.AddRange(failures)
        Me.Failures = failList.AsReadOnly()
        Me.MoreFailures = moreFailures
        Me.JobReason = If(jobReason, String.Empty)
        Me.UpdatedAt = If(updatedAt, String.Empty)
        Me.DoneAt = If(doneAt, String.Empty)
        Me.Fallback = If(fallback, New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.None))
    End Sub

    Public Shared Function FromAnswer(answer As RemoteControlAnswer,
                                      Optional requestedDirection As String = RemoteControlPeerCopyLimits.DirectionPull,
                                      Optional sourceAdvertisesPush As Boolean = False) As RemoteControlPeerCopyStatusResult
        If answer Is Nothing Then
            Dim fb As New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, RemoteControlTimeoutAnswer.Reason)
            Return New RemoteControlPeerCopyStatusResult(False, RemoteControlStatus.Failed, 2, RemoteControlTimeoutAnswer.Reason,
                                                         String.Empty, RemoteControlPeerCopyState.Unknown, String.Empty,
                                                         String.Empty, String.Empty, 0, 0, 0, 0, String.Empty, 0, 0,
                                                         Nothing, False, Nothing, False, String.Empty, String.Empty, String.Empty, fb)
        End If
        If answer.Status <> RemoteControlStatus.Done OrElse String.IsNullOrEmpty(answer.DataJson) Then
            Dim reason As String = If(answer.Reason, String.Empty)
            Dim fb As RemoteControlPeerCopyFallback = If(
                String.Equals(reason, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal),
                New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SecurityRefusal, reason),
                New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, reason))
            Return New RemoteControlPeerCopyStatusResult(False, answer.Status, answer.ExitCode, reason,
                                                         String.Empty, RemoteControlPeerCopyState.Unknown, String.Empty,
                                                         String.Empty, String.Empty, 0, 0, 0, 0, String.Empty, 0, 0,
                                                         Nothing, False, Nothing, False, String.Empty, String.Empty, String.Empty, fb)
        End If

        Try
            Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
                Dim root As JsonElement = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Return Unreadable(answer)
                End If
                Dim jobId As String = PeerCopyJson.ReadString(root, "jobId")
                Dim stateToken As String = PeerCopyJson.ReadString(root, "state")
                Dim state As RemoteControlPeerCopyState = RemoteControlPeerCopyState.Unknown
                RemoteControlPeerCopyStates.TryParse(stateToken, state)
                Dim direction As String = PeerCopyJson.ReadString(root, "direction")
                Dim transport As String = PeerCopyJson.ReadString(root, "transport")
                Dim filesDone As Long = PeerCopyJson.ReadInt64(root, "filesDone")
                Dim filesTotal As Long = PeerCopyJson.ReadInt64(root, "filesTotal")
                Dim bytesDone As Long = PeerCopyJson.ReadInt64(root, "bytesDone")
                Dim bytesTotal As Long = PeerCopyJson.ReadInt64(root, "bytesTotal")
                Dim currentFile As String = PeerCopyJson.ReadString(root, "currentFile")
                Dim completedCount As Long = PeerCopyJson.ReadInt64(root, "completedCount")
                Dim failedCount As Long = PeerCopyJson.ReadInt64(root, "failedCount")
                Dim moreCompleted As Boolean = PeerCopyJson.ReadBool(root, "moreCompleted")
                Dim moreFailures As Boolean = PeerCopyJson.ReadBool(root, "moreFailures")
                Dim jobReason As String = PeerCopyJson.ReadString(root, "reason")
                Dim updatedAt As String = PeerCopyJson.ReadString(root, "updatedAt")
                Dim doneAt As String = PeerCopyJson.ReadString(root, "doneAt")

                Dim completed As New List(Of RemoteControlPeerCopyCompletedItem)()
                Dim completedEl As JsonElement = Nothing
                If root.TryGetProperty("completedItems", completedEl) AndAlso completedEl.ValueKind = JsonValueKind.Array Then
                    For Each entry As JsonElement In completedEl.EnumerateArray()
                        If entry.ValueKind <> JsonValueKind.Object Then Continue For
                        completed.Add(New RemoteControlPeerCopyCompletedItem(
                            PeerCopyJson.ReadString(entry, "name"),
                            PeerCopyJson.ReadString(entry, "targetName"),
                            PeerCopyJson.ReadInt64(entry, "files"),
                            PeerCopyJson.ReadInt64(entry, "bytes"),
                            PeerCopyJson.ReadBool(entry, "verified")))
                    Next
                End If

                Dim failures As New List(Of RemoteControlPeerCopyFailure)()
                Dim failuresEl As JsonElement = Nothing
                If root.TryGetProperty("failures", failuresEl) AndAlso failuresEl.ValueKind = JsonValueKind.Array Then
                    For Each entry As JsonElement In failuresEl.EnumerateArray()
                        If entry.ValueKind <> JsonValueKind.Object Then Continue For
                        failures.Add(New RemoteControlPeerCopyFailure(
                            PeerCopyJson.ReadString(entry, "item"),
                            PeerCopyJson.ReadString(entry, "path"),
                            PeerCopyJson.ReadString(entry, "reason")))
                    Next
                End If

                Dim currentFiles As New List(Of RemoteControlPeerCopyCurrentFile)()
                Dim currentFilesEl As JsonElement = Nothing
                Dim reportsCurrentFiles As Boolean =
                    root.TryGetProperty("currentFiles", currentFilesEl) AndAlso currentFilesEl.ValueKind = JsonValueKind.Array
                If reportsCurrentFiles Then
                    For Each entry As JsonElement In currentFilesEl.EnumerateArray()
                        If entry.ValueKind <> JsonValueKind.Object Then Continue For
                        currentFiles.Add(New RemoteControlPeerCopyCurrentFile(
                            PeerCopyJson.ReadString(entry, "path"),
                            PeerCopyJson.ReadInt64(entry, "bytesDone"),
                            PeerCopyJson.ReadInt64(entry, "bytesTotal")))
                    Next
                End If

                Dim effectiveDir As String = If(direction.Length > 0, direction, requestedDirection)
                Dim preliminary As New RemoteControlPeerCopyStatusResult(
                    True, answer.Status, answer.ExitCode, If(answer.Reason, String.Empty),
                    jobId, state, stateToken, direction, transport,
                    filesDone, filesTotal, bytesDone, bytesTotal, currentFile,
                    completedCount, failedCount, completed, moreCompleted, failures, moreFailures,
                    jobReason, updatedAt, doneAt, Nothing)
                preliminary._currentFiles = currentFiles.AsReadOnly()
                preliminary._reportsCurrentFiles = reportsCurrentFiles
                Dim fb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.ClassifyStatus(preliminary, effectiveDir, sourceAdvertisesPush)
                Return preliminary.WithFallback(fb)
            End Using
        Catch ex As JsonException
            Return Unreadable(answer)
        End Try
    End Function

    Friend Function WithMergedPages(completed As IEnumerable(Of RemoteControlPeerCopyCompletedItem),
                                    moreCompleted As Boolean,
                                    failures As IEnumerable(Of RemoteControlPeerCopyFailure),
                                    moreFailures As Boolean,
                                    fallback As RemoteControlPeerCopyFallback) As RemoteControlPeerCopyStatusResult
        Return CarryCurrentFiles(New RemoteControlPeerCopyStatusResult(
            Succeeded, Status, ExitCode, Reason, JobId, State, StateToken, Direction, Transport,
            FilesDone, FilesTotal, BytesDone, BytesTotal, CurrentFile,
            CompletedCount, FailedCount, completed, moreCompleted, failures, moreFailures,
            JobReason, UpdatedAt, DoneAt, fallback))
    End Function

    Friend Function WithFallback(fallback As RemoteControlPeerCopyFallback) As RemoteControlPeerCopyStatusResult
        Return CarryCurrentFiles(New RemoteControlPeerCopyStatusResult(
            Succeeded, Status, ExitCode, Reason, JobId, State, StateToken, Direction, Transport,
            FilesDone, FilesTotal, BytesDone, BytesTotal, CurrentFile,
            CompletedCount, FailedCount, CompletedItems, MoreCompleted, Failures, MoreFailures,
            JobReason, UpdatedAt, DoneAt, fallback))
    End Function

    Private Shared Function Unreadable(answer As RemoteControlAnswer) As RemoteControlPeerCopyStatusResult
        Return New RemoteControlPeerCopyStatusResult(
            False, RemoteControlStatus.Failed, answer.ExitCode, RemoteControlPeerCopyReasons.CopyFailed,
            String.Empty, RemoteControlPeerCopyState.Unknown, String.Empty, String.Empty, String.Empty,
            0, 0, 0, 0, String.Empty, 0, 0, Nothing, False, Nothing, False,
            RemoteControlPeerCopyReasons.CopyFailed, String.Empty, String.Empty,
            New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, RemoteControlPeerCopyReasons.CopyFailed))
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyStatusResult)
    End Function

End Class

''' <summary>Typed result of <c>share peer-copy-cancel</c>.</summary>
Public NotInheritable Class RemoteControlPeerCopyCancelResult

    Public ReadOnly Property Succeeded As Boolean
    Public ReadOnly Property JobId As String
    Public ReadOnly Property Cancelled As Boolean
    Public ReadOnly Property Status As RemoteControlStatus
    Public ReadOnly Property ExitCode As Integer
    Public ReadOnly Property Reason As String

    Public Sub New(succeeded As Boolean, jobId As String, cancelled As Boolean,
                   status As RemoteControlStatus, exitCode As Integer, reason As String)
        Me.Succeeded = succeeded
        Me.JobId = If(jobId, String.Empty)
        Me.Cancelled = cancelled
        Me.Status = status
        Me.ExitCode = exitCode
        Me.Reason = If(reason, String.Empty)
    End Sub

    Public Shared Function FromAnswer(answer As RemoteControlAnswer, Optional fallbackJobId As String = "") As RemoteControlPeerCopyCancelResult
        If answer Is Nothing Then
            Return New RemoteControlPeerCopyCancelResult(False, fallbackJobId, False, RemoteControlStatus.Failed, 2, RemoteControlTimeoutAnswer.Reason)
        End If
        Dim jobId As String = If(fallbackJobId, String.Empty)
        Dim cancelled As Boolean = False
        If answer.Status = RemoteControlStatus.Done AndAlso Not String.IsNullOrEmpty(answer.DataJson) Then
            Try
                Using doc As JsonDocument = JsonDocument.Parse(answer.DataJson)
                    Dim root As JsonElement = doc.RootElement
                    If root.ValueKind = JsonValueKind.Object Then
                        Dim parsedId As String = PeerCopyJson.ReadString(root, "jobId")
                        If parsedId.Length > 0 Then jobId = parsedId
                        cancelled = PeerCopyJson.ReadBool(root, "cancelled")
                    End If
                End Using
            Catch ex As JsonException
                Return New RemoteControlPeerCopyCancelResult(False, jobId, False, RemoteControlStatus.Failed, answer.ExitCode, RemoteControlPeerCopyReasons.CopyFailed)
            End Try
            Return New RemoteControlPeerCopyCancelResult(True, jobId, cancelled, answer.Status, answer.ExitCode, If(answer.Reason, String.Empty))
        End If
        Return New RemoteControlPeerCopyCancelResult(False, jobId, False, answer.Status, answer.ExitCode, If(answer.Reason, String.Empty))
    End Function

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyCancelResult)
    End Function

End Class

''' <summary>Automatic fallback classifier implementing REMOTE-CONTROL 0.38 rule 38.</summary>
Public Module RemoteControlPeerCopyClassifier

    Public Function Classify(status As RemoteControlStatus,
                             reason As String,
                             direction As String,
                             sourceAdvertisesPush As Boolean,
                             filesDone As Long,
                             Optional isMidTransfer As Boolean = False) As RemoteControlPeerCopyFallback
        Dim token As String = If(reason, String.Empty)

        ' Security refusal is unconditional: never retry unpinned, never silently fall back.
        If String.Equals(token, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SecurityRefusal, token)
        End If

        If Not isMidTransfer AndAlso (status = RemoteControlStatus.Done OrElse status = RemoteControlStatus.Accepted) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.None, token)
        End If

        If isMidTransfer AndAlso filesDone > 0 Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.FallbackUnverifiedOnly, token)
        End If

        If String.Equals(token, RemoteControlPeerCopyReasons.DirectUnreachable, StringComparison.Ordinal) AndAlso
           String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal) AndAlso
           sourceAdvertisesPush AndAlso
           filesDone = 0 Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.TryPushThenFallback, token)
        End If

        If Not isMidTransfer AndAlso filesDone = 0 AndAlso IsPreTransferFallbackReason(token) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, token)
        End If

        If isMidTransfer AndAlso filesDone = 0 AndAlso IsMidTransferFallbackReason(token) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, token)
        End If

        Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, token)
    End Function

    Public Function ClassifyStatus(statusResult As RemoteControlPeerCopyStatusResult,
                                   direction As String,
                                   sourceAdvertisesPush As Boolean) As RemoteControlPeerCopyFallback
        If statusResult Is Nothing Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, RemoteControlPeerCopyReasons.CopyFailed)
        End If
        Dim primaryReason As String = If(statusResult.JobReason.Length > 0, statusResult.JobReason, statusResult.Reason)
        If String.Equals(primaryReason, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal) OrElse
           String.Equals(statusResult.Reason, RemoteControlPeerCopyReasons.HostKeyMismatch, StringComparison.Ordinal) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SecurityRefusal, RemoteControlPeerCopyReasons.HostKeyMismatch)
        End If
        If Not statusResult.Succeeded Then
            ' A failed status poll (timeout, unavailable, control-stream drop) never proves the job failed;
            ' returning SurfaceError prevents a duplicate relayed copy while the job may still be running.
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, statusResult.Reason)
        End If
        If statusResult.State = RemoteControlPeerCopyState.Running OrElse statusResult.State = RemoteControlPeerCopyState.Done Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.None, statusResult.JobReason)
        End If
        If statusResult.State = RemoteControlPeerCopyState.Cancelled AndAlso
           Not String.Equals(statusResult.JobReason, RemoteControlPeerCopyReasons.ControllerTimeout, StringComparison.Ordinal) Then
            Return New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, statusResult.JobReason)
        End If
        Return Classify(RemoteControlStatus.Failed, primaryReason, direction, sourceAdvertisesPush, statusResult.FilesDone, True)
    End Function

    Public Function ComputeRemainingUnverifiedItems(requestedItems As IEnumerable(Of String),
                                                    completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem)) As IReadOnlyList(Of String)
        Dim verified As New HashSet(Of String)(StringComparer.Ordinal)
        If completedItems IsNot Nothing Then
            For Each item As RemoteControlPeerCopyCompletedItem In completedItems
                If item IsNot Nothing AndAlso item.Verified AndAlso item.Name.Length > 0 Then
                    verified.Add(item.Name)
                End If
            Next
        End If
        Dim remaining As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If requestedItems IsNot Nothing Then
            For Each name As String In requestedItems
                If String.IsNullOrEmpty(name) Then Continue For
                If Not verified.Contains(name) AndAlso seen.Add(name) Then
                    remaining.Add(name)
                End If
            Next
        End If
        Return remaining.AsReadOnly()
    End Function

    Private Function IsPreTransferFallbackReason(token As String) As Boolean
        Select Case token
            Case "unsupported",
                 "unknown-verb",
                 "unavailable",
                 "not-permitted",
                 "declined",
                 "busy",
                 "timeout",
                 RemoteControlPeerCopyReasons.DirectUnreachable,
                 RemoteControlPeerCopyReasons.PinRequired,
                 RemoteControlPeerCopyReasons.ProtectionUnsupported,
                 RemoteControlPeerCopyReasons.ResourceNotFound
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Function IsMidTransferFallbackReason(token As String) As Boolean
        Select Case token
            Case RemoteControlPeerCopyReasons.PeerDisconnected,
                 RemoteControlPeerCopyReasons.CopyFailed,
                 RemoteControlPeerCopyReasons.ControllerTimeout,
                 RemoteControlPeerCopyReasons.DirectUnreachable,
                 RemoteControlPeerCopyReasons.PinRequired,
                 RemoteControlPeerCopyReasons.ProtectionUnsupported,
                 RemoteControlPeerCopyReasons.ResourceNotFound
                Return True
            Case Else
                Return False
        End Select
    End Function

End Module

''' <summary>Capability inspection helpers for a target's remote <c>commands</c> manifest.</summary>
Public Module RemoteControlPeerCopyManifest

    Public Function SupportsPeerCopy(manifest As RemoteControlOfferedManifest) As Boolean
        Return FindStartVerb(manifest) IsNot Nothing
    End Function

    Public Function SupportsDirection(manifest As RemoteControlOfferedManifest, direction As String) As Boolean
        Dim startVerb As RemoteControlOfferedVerb = FindStartVerb(manifest)
        If startVerb Is Nothing Then Return False
        Return VerbSupportsDirection(startVerb.Args, direction)
    End Function

    Friend Function VerbSupportsDirection(args As IReadOnlyList(Of RemoteControlOfferedArg), direction As String) As Boolean
        If Not RemoteControlPeerCopyValidation.IsValidDirection(direction) Then Return False
        If args IsNot Nothing Then
            For Each arg As RemoteControlOfferedArg In args
                If arg Is Nothing OrElse Not String.Equals(arg.Name, "direction", StringComparison.Ordinal) Then Continue For
                If arg.Values Is Nothing OrElse arg.Values.Count = 0 Then
                    Return String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
                End If
                For Each value As String In arg.Values
                    If String.Equals(value, direction, StringComparison.Ordinal) Then Return True
                Next
                Return False
            Next
        End If
        Return String.Equals(direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal)
    End Function

    Private Function FindStartVerb(manifest As RemoteControlOfferedManifest) As RemoteControlOfferedVerb
        If manifest Is Nothing OrElse manifest.Verbs Is Nothing Then Return Nothing
        For Each verb As RemoteControlOfferedVerb In manifest.Verbs
            If verb IsNot Nothing AndAlso String.Equals(verb.Name, RemoteControlPeerCopyVerbs.Start, StringComparison.Ordinal) Then
                Return verb
            End If
        Next
        Return Nothing
    End Function

End Module

''' <summary>Result of verified-only Move deletion on the source device (REMOTE-CONTROL 0.38 rule 38).</summary>
Public NotInheritable Class RemoteControlPeerCopyMoveDeleteResult

    Public ReadOnly Property DeletedItems As IReadOnlyList(Of String)
    Public ReadOnly Property SkippedUnverifiedItems As IReadOnlyList(Of String)
    Public ReadOnly Property DeleteFailedItems As IReadOnlyList(Of String)

    Public Sub New(deletedItems As IEnumerable(Of String),
                   skippedUnverifiedItems As IEnumerable(Of String),
                   deleteFailedItems As IEnumerable(Of String))
        Dim deleted As New List(Of String)()
        If deletedItems IsNot Nothing Then deleted.AddRange(deletedItems)
        Me.DeletedItems = deleted.AsReadOnly()
        Dim skipped As New List(Of String)()
        If skippedUnverifiedItems IsNot Nothing Then skipped.AddRange(skippedUnverifiedItems)
        Me.SkippedUnverifiedItems = skipped.AsReadOnly()
        Dim failed As New List(Of String)()
        If deleteFailedItems IsNot Nothing Then failed.AddRange(deleteFailedItems)
        Me.DeleteFailedItems = failed.AsReadOnly()
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlPeerCopyMoveDeleteResult)
    End Function

End Class

''' <summary>Verified-only Move deletion helper: deletes source items ONLY when <c>verified: true</c> was reported.</summary>
Public Module RemoteControlPeerCopyMoveHelper

    Public Function FilterDeletableItems(requestedItems As IEnumerable(Of String),
                                         completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem)) As IReadOnlyList(Of String)
        Dim verified As New HashSet(Of String)(StringComparer.Ordinal)
        Dim unverified As New HashSet(Of String)(StringComparer.Ordinal)
        If completedItems IsNot Nothing Then
            For Each item As RemoteControlPeerCopyCompletedItem In completedItems
                If item Is Nothing OrElse Not RemoteControlPeerCopyValidation.IsValidItemName(item.Name) Then Continue For
                If item.Verified Then
                    verified.Add(item.Name)
                Else
                    unverified.Add(item.Name)
                End If
            Next
        End If
        Dim deletable As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        If requestedItems IsNot Nothing Then
            For Each name As String In requestedItems
                If Not RemoteControlPeerCopyValidation.IsValidItemName(name) Then Continue For
                If verified.Contains(name) AndAlso Not unverified.Contains(name) AndAlso seen.Add(name) Then
                    deletable.Add(name)
                End If
            Next
        End If
        Return deletable.AsReadOnly()
    End Function

    Public Function FilterDeletableItems(requestedItems As IEnumerable(Of String),
                                         status As RemoteControlPeerCopyStatusResult,
                                         expectedJobId As String) As IReadOnlyList(Of String)
        If status Is Nothing OrElse
           Not status.Succeeded OrElse
           Not status.IsTerminal OrElse
           status.MoreCompleted OrElse
           status.MoreFailures OrElse
           String.IsNullOrEmpty(expectedJobId) OrElse
           Not String.Equals(status.JobId, expectedJobId, StringComparison.Ordinal) Then
            Return Array.Empty(Of String)()
        End If
        Dim failedItems As New HashSet(Of String)(StringComparer.Ordinal)
        If status.Failures IsNot Nothing Then
            For Each failure As RemoteControlPeerCopyFailure In status.Failures
                If failure IsNot Nothing AndAlso failure.Item.Length > 0 Then
                    failedItems.Add(failure.Item)
                End If
            Next
        End If
        Dim candidates As IReadOnlyList(Of String) = FilterDeletableItems(requestedItems, status.CompletedItems)
        Dim safe As New List(Of String)(candidates.Count)
        For Each name As String In candidates
            If Not failedItems.Contains(name) Then safe.Add(name)
        Next
        Return safe.AsReadOnly()
    End Function

    Public Function DeleteVerifiedSourceItemsAsync(requestedItems As IEnumerable(Of String),
                                                   completedItems As IEnumerable(Of RemoteControlPeerCopyCompletedItem),
                                                   deleteSourceItemAsync As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                   Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyMoveDeleteResult)
        Dim deletable As IReadOnlyList(Of String) = FilterDeletableItems(requestedItems, completedItems)
        Return DeleteFilteredSourceItemsAsync(requestedItems, deletable, deleteSourceItemAsync, ct)
    End Function

    Public Function DeleteVerifiedSourceItemsAsync(requestedItems As IEnumerable(Of String),
                                                   status As RemoteControlPeerCopyStatusResult,
                                                   expectedJobId As String,
                                                   deleteSourceItemAsync As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                   Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyMoveDeleteResult)
        Dim deletable As IReadOnlyList(Of String) = FilterDeletableItems(requestedItems, status, expectedJobId)
        Return DeleteFilteredSourceItemsAsync(requestedItems, deletable, deleteSourceItemAsync, ct)
    End Function

    Private Async Function DeleteFilteredSourceItemsAsync(requestedItems As IEnumerable(Of String),
                                                          deletable As IReadOnlyList(Of String),
                                                          deleteSourceItemAsync As Func(Of String, CancellationToken, Task(Of Boolean)),
                                                          ct As CancellationToken) As Task(Of RemoteControlPeerCopyMoveDeleteResult)
        If deleteSourceItemAsync Is Nothing Then Throw New ArgumentNullException(NameOf(deleteSourceItemAsync))
        Dim requestedList As New List(Of String)()
        Dim seenReq As New HashSet(Of String)(StringComparer.Ordinal)
        If requestedItems IsNot Nothing Then
            For Each item As String In requestedItems
                If String.IsNullOrEmpty(item) Then Continue For
                If seenReq.Add(item) Then requestedList.Add(item)
            Next
        End If
        Dim deletableSet As New HashSet(Of String)(deletable, StringComparer.Ordinal)
        Dim deleted As New List(Of String)()
        Dim skipped As New List(Of String)()
        Dim failed As New List(Of String)()

        For Each item As String In requestedList
            If Not deletableSet.Contains(item) Then
                skipped.Add(item)
                Continue For
            End If
            ct.ThrowIfCancellationRequested()
            Dim ok As Boolean = False
            Try
                ok = Await deleteSourceItemAsync.Invoke(item, ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                ok = False
            End Try
            If ok Then
                deleted.Add(item)
            Else
                failed.Add(item)
            End If
        Next

        Return New RemoteControlPeerCopyMoveDeleteResult(deleted, skipped, failed)
    End Function

End Module

''' <summary>Typed controller client helper for <c>share peer-copy-start</c>, paginated <c>share peer-copy-status</c>,
''' and <c>share peer-copy-cancel</c> over any <see cref="IRemoteCommandCarrier"/>.</summary>
Public NotInheritable Class RemoteControlPeerCopyClient

    Private Sub New()
    End Sub

    Public Shared Async Function StartAsync(carrier As IRemoteCommandCarrier,
                                            destinationTarget As RemoteControlTargetDevice,
                                            request As RemoteControlPeerCopyStartRequest,
                                            Optional sourceTarget As RemoteControlTargetDevice = Nothing,
                                            Optional sourceAdvertisesPush As Boolean = False,
                                            Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStartResult)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Dim invalidField As String = Nothing
        If Not request.Validate(invalidField) Then
            Throw New ArgumentException("Invalid peer-copy start argument: " & invalidField, NameOf(request))
        End If

        If destinationTarget Is Nothing OrElse Not destinationTarget.CanSeal Then
            Dim missingReason As String = If(destinationTarget Is Nothing, "unavailable", "unsupported")
            Dim fb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
                RemoteControlStatus.Failed, missingReason, request.Direction, False, 0, False)
            Return New RemoteControlPeerCopyStartResult(False, String.Empty, RemoteControlPeerCopyState.Unknown,
                                                        request.Direction, String.Empty,
                                                        If(destinationTarget Is Nothing, String.Empty, destinationTarget.DeviceId),
                                                        False, RemoteControlStatus.Failed, 1, missingReason, fb, Nothing)
        End If

        Dim now As DateTimeOffset = DateTimeOffset.UtcNow
        Dim waitMs As Integer = StartWaitMs(destinationTarget, request.ConnectTimeoutSeconds)
        Dim primaryAsk As RemoteControlAsk = request.ToAsk(destinationTarget, ExchangeIds.NewId(), now)
        Dim primaryOutcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, primaryAsk, waitMs, now, ct).ConfigureAwait(False)
        Dim primaryResult As RemoteControlPeerCopyStartResult = RemoteControlPeerCopyStartResult.FromAnswer(
            primaryOutcome.Answer, destinationTarget.DeviceId, request.Direction, sourceAdvertisesPush, usedPushFallback:=False)

        If primaryResult.Accepted Then Return primaryResult

        If String.Equals(request.Direction, RemoteControlPeerCopyLimits.DirectionPull, StringComparison.Ordinal) AndAlso
           primaryResult.Fallback.ShouldTryPush AndAlso
           sourceTarget IsNot Nothing AndAlso
           sourceTarget.CanSeal Then
            Dim pushRequest As RemoteControlPeerCopyStartRequest = request.WithDirection(RemoteControlPeerCopyLimits.DirectionPush)
            Dim pushNow As DateTimeOffset = DateTimeOffset.UtcNow
            Dim pushWaitMs As Integer = StartWaitMs(sourceTarget, pushRequest.ConnectTimeoutSeconds)
            Dim pushAsk As RemoteControlAsk = pushRequest.ToAsk(sourceTarget, ExchangeIds.NewId(), pushNow)
            Dim pushOutcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, pushAsk, pushWaitMs, pushNow, ct).ConfigureAwait(False)
            ' sourceAdvertisesPush:=False guarantees at most one push retry before relayed fallback.
            Return RemoteControlPeerCopyStartResult.FromAnswer(
                pushOutcome.Answer, sourceTarget.DeviceId, RemoteControlPeerCopyLimits.DirectionPush,
                sourceAdvertisesPush:=False, usedPushFallback:=True)
        End If

        Return primaryResult
    End Function

    Public Shared Async Function GetStatusPageAsync(carrier As IRemoteCommandCarrier,
                                                    executorTarget As RemoteControlTargetDevice,
                                                    request As RemoteControlPeerCopyStatusRequest,
                                                    Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStatusResult)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        If executorTarget Is Nothing Then Throw New ArgumentNullException(NameOf(executorTarget))
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Dim invalidField As String = Nothing
        If Not request.Validate(invalidField) Then
            Throw New ArgumentException("Invalid peer-copy status argument: " & invalidField, NameOf(request))
        End If
        Dim now As DateTimeOffset = DateTimeOffset.UtcNow
        Dim waitMs As Integer = RemoteControlWaits.WaitMs(executorTarget.Transport, 0, RemoteControlLimits.TtlDefaultSeconds, False, 0)
        Dim ask As RemoteControlAsk = request.ToAsk(executorTarget, ExchangeIds.NewId(), now)
        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, ask, waitMs, now, ct).ConfigureAwait(False)
        Return RemoteControlPeerCopyStatusResult.FromAnswer(outcome.Answer)
    End Function

    Public Shared Async Function CollectStatusAsync(carrier As IRemoteCommandCarrier,
                                                    executorTarget As RemoteControlTargetDevice,
                                                    jobId As String,
                                                    Optional pageLimit As Integer = RemoteControlPeerCopyLimits.PageLimitDefault,
                                                    Optional maxPages As Integer = 256,
                                                    Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyStatusResult)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        If executorTarget Is Nothing Then Throw New ArgumentNullException(NameOf(executorTarget))
        If Not RemoteControlPeerCopyValidation.IsValidJobId(jobId) Then
            Throw New ArgumentException("Invalid peer-copy job-id", NameOf(jobId))
        End If
        If pageLimit < 1 OrElse pageLimit > RemoteControlPeerCopyLimits.PageLimitMax Then
            Throw New ArgumentOutOfRangeException(NameOf(pageLimit))
        End If
        If maxPages < 1 Then
            Throw New ArgumentOutOfRangeException(NameOf(maxPages))
        End If

        Dim itemOffset As Integer = 0
        Dim failureOffset As Integer = 0
        Dim needItems As Boolean = True
        Dim needFailures As Boolean = True
        Dim mergedCompleted As New List(Of RemoteControlPeerCopyCompletedItem)()
        Dim mergedFailures As New List(Of RemoteControlPeerCopyFailure)()
        Dim lastPage As RemoteControlPeerCopyStatusResult = Nothing

        For pageIndex As Integer = 1 To maxPages
            ct.ThrowIfCancellationRequested()
            Dim req As New RemoteControlPeerCopyStatusRequest(
                jobId, itemOffset, If(needItems, pageLimit, 0), failureOffset, If(needFailures, pageLimit, 0))
            Dim page As RemoteControlPeerCopyStatusResult = Await GetStatusPageAsync(carrier, executorTarget, req, ct).ConfigureAwait(False)
            If Not page.Succeeded Then
                If lastPage Is Nothing Then Return page
                Dim failFallback As RemoteControlPeerCopyFallback = If(
                    page.Fallback.IsSecurityRefusal,
                    page.Fallback,
                    New RemoteControlPeerCopyFallback(RemoteControlPeerCopyFallbackAction.SurfaceError, page.Reason))
                Return lastPage.CarryCurrentFiles(New RemoteControlPeerCopyStatusResult(
                    False, page.Status, page.ExitCode, page.Reason,
                    lastPage.JobId, lastPage.State, lastPage.StateToken, lastPage.Direction, lastPage.Transport,
                    lastPage.FilesDone, lastPage.FilesTotal, lastPage.BytesDone, lastPage.BytesTotal, lastPage.CurrentFile,
                    lastPage.CompletedCount, lastPage.FailedCount, mergedCompleted, needItems, mergedFailures, needFailures,
                    lastPage.JobReason, lastPage.UpdatedAt, lastPage.DoneAt, failFallback))
            End If

            lastPage = page
            Dim itemsAdded As Integer = page.CompletedItems.Count
            Dim failuresAdded As Integer = page.Failures.Count
            If itemsAdded > 0 Then mergedCompleted.AddRange(page.CompletedItems)
            If failuresAdded > 0 Then mergedFailures.AddRange(page.Failures)

            itemOffset += itemsAdded
            failureOffset += failuresAdded

            ' Guard against non-advancing executors claiming more rows.
            needItems = page.MoreCompleted AndAlso itemsAdded > 0
            needFailures = page.MoreFailures AndAlso failuresAdded > 0
            If Not needItems AndAlso Not needFailures Then Exit For
        Next

        Dim finalDirection As String = If(lastPage.Direction.Length > 0, lastPage.Direction, RemoteControlPeerCopyLimits.DirectionPull)
        Dim finalMerged As RemoteControlPeerCopyStatusResult = lastPage.WithMergedPages(
            mergedCompleted, needItems, mergedFailures, needFailures, Nothing)
        Return finalMerged.WithFallback(RemoteControlPeerCopyClassifier.ClassifyStatus(finalMerged, finalDirection, False))
    End Function

    Public Shared Async Function CancelAsync(carrier As IRemoteCommandCarrier,
                                             executorTarget As RemoteControlTargetDevice,
                                             jobId As String,
                                             Optional ct As CancellationToken = Nothing) As Task(Of RemoteControlPeerCopyCancelResult)
        If carrier Is Nothing Then Throw New ArgumentNullException(NameOf(carrier))
        If executorTarget Is Nothing Then Throw New ArgumentNullException(NameOf(executorTarget))
        Dim req As New RemoteControlPeerCopyCancelRequest(jobId)
        Dim invalidField As String = Nothing
        If Not req.Validate(invalidField) Then
            Throw New ArgumentException("Invalid peer-copy cancel argument: " & invalidField, NameOf(jobId))
        End If
        Dim now As DateTimeOffset = DateTimeOffset.UtcNow
        Dim waitMs As Integer = RemoteControlWaits.WaitMs(executorTarget.Transport, 0, RemoteControlLimits.TtlDefaultSeconds, False, 0)
        Dim ask As RemoteControlAsk = req.ToAsk(executorTarget, ExchangeIds.NewId(), now)
        Dim outcome As RemoteControlSendOutcome = Await RemoteControlController.SendAsync(carrier, ask, waitMs, now, ct).ConfigureAwait(False)
        Return RemoteControlPeerCopyCancelResult.FromAnswer(outcome.Answer, jobId)
    End Function

    Private Shared Function StartWaitMs(target As RemoteControlTargetDevice, connectTimeoutSeconds As Integer) As Integer
        Return RemoteControlWaits.WaitMs(target.Transport, connectTimeoutSeconds * 1000, RemoteControlLimits.TtlDefaultSeconds, False, 0)
    End Function

End Class

Friend Module PeerCopyJson

    Friend Function ReadString(element As JsonElement, name As String) As String
        Dim prop As JsonElement = Nothing
        If element.ValueKind = JsonValueKind.Object AndAlso
           element.TryGetProperty(name, prop) AndAlso
           prop.ValueKind = JsonValueKind.String Then
            Return If(prop.GetString(), String.Empty)
        End If
        Return String.Empty
    End Function

    Friend Function ReadInt64(element As JsonElement, name As String) As Long
        Dim prop As JsonElement = Nothing
        Dim value As Long = 0
        If element.ValueKind = JsonValueKind.Object AndAlso
           element.TryGetProperty(name, prop) AndAlso
           prop.ValueKind = JsonValueKind.Number AndAlso
           prop.TryGetInt64(value) Then
            Return value
        End If
        Return 0
    End Function

    Friend Function ReadBool(element As JsonElement, name As String) As Boolean
        Dim prop As JsonElement = Nothing
        If element.ValueKind = JsonValueKind.Object AndAlso
           element.TryGetProperty(name, prop) AndAlso
           prop.ValueKind = JsonValueKind.True Then
            Return True
        End If
        Return False
    End Function

End Module
#End If
