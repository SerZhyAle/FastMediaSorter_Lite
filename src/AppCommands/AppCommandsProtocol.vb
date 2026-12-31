Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Text
Imports Sza.AppCommandsKit

' FMSWIN-1583: Product-specific adapter between Fast Media Sorter & Sharing for Windows and
' Sza.AppCommandsKit (APP-COMMANDS wire profile and REMOTE-CONTROL remote manifest rules).
' No #If Not NETFRAMEWORK seam: compiled on net48 (Lite.Tests net48 leg and Build-CliDocs.ps1)
' and on net10.0-windows (modern viewer, Share Manager, Lite.Tests, Companion.Tests).
Namespace AppCommands

    Friend Module AppCommandsProtocol

        Friend Const Escaping As AppJsonEscaping = AppJsonEscaping.Minimal
        Friend Const PowerCancelledReason As String = "power-cancelled"

        Friend Const ExtraCallerPid As String = "callerPid"
        Friend Const ExtraCallerElevated As String = "callerElevated"
        Friend Const ExtraIssuedAtMs As String = "issuedAtMs"
        Friend Const ExtraTruncated As String = "truncated"
        Friend Const ExtraRemoteMessage As String = "remoteMessage"

        ''' <summary>FMS request wire member order: legacy before requestId, plus FMS extra fields.</summary>
        Friend ReadOnly FmsRequestLayout As New AppLineLayout(
            "schemaVersion", "command", "args", "workingDir", "origin", "legacy", "requestId", "wait",
            "resultPath", "eventsPath", "replyPath", ExtraCallerPid, ExtraCallerElevated, ExtraIssuedAtMs)

        ''' <summary>FMS response wire member order (standard contract reply).</summary>
        Friend ReadOnly FmsResponseLayout As AppLineLayout = AppLineLayout.ContractReply

        ''' <summary>Standard contract reason table plus the FMS remote power-cancelled token.</summary>
        Friend ReadOnly FmsReasonTable As AppReasonTable =
            AppReasonTable.Standard.With(PowerCancelledReason, AppCommandStatus.Refused, AppExitCode.Stopped)

        Private ReadOnly LocalOnlyFlags As New ConditionalWeakTable(Of AppManifestArg, Object)()
        Private ReadOnly LocalOnlyMarker As New Object()

        ''' <summary>Parser switch preset preserving FMS command-line semantics byte for byte.</summary>
        Friend Function CreateParseOptions(Optional allowRemoteArrayKind As Boolean = False) As AppCommandParseOptions
            Return New AppCommandParseOptions With {
                .BoolNextWord = AppBoolNextWordMode.Never,
                .DuplicateOptions = AppDuplicateOptionMode.KeepAll,
                .DashOptionValues = AppDashValueMode.InlineOnly,
                .BoolValueIgnoreCase = False,
                .EnumValueIgnoreCase = False,
                .NormalizeGuid = False,
                .SizeCheck = AppSizeCheckMode.BeforeVerb,
                .PositionalValues = AppPositionalMode.Declared,
                .AllowPositionalAsNamedOption = False,
                .AllowHelpSpellings = False,
                .ResolveAliases = False,
                .EmptyCommandLine = AppEmptyCommandLineMode.Refuse,
                .UseDefaultFor = False,
                .RejectSingleDashAndSlashAsUnknownOption = True,
                .EchoNonVerbOffendingWord = False,
                .AllowRemoteArrayKind = allowRemoteArrayKind
            }
        End Function

        Friend ReadOnly FmsParseOptions As AppCommandParseOptions = CreateParseOptions(False)

        ' The FMS detail tokens a viewer refusal carries: which sentence to say.
        Friend Const DetailUnknownVerb As String = "unknown-verb"
        Friend Const DetailUnknownOption As String = "unknown-option"
        Friend Const DetailMissingValue As String = "missing-value"
        Friend Const DetailBadValue As String = "bad-value"
        Friend Const DetailMissingArgument As String = "missing-argument"
        Friend Const DetailExtraValue As String = "extra-value"
        Friend Const DetailRequestTooLarge As String = "request-too-large"
        Friend Const DetailArgumentTooLarge As String = "argument-too-large"

        ''' <summary>Maps a library parse refusal detail to the FMS detail token.</summary>
        Friend Function MapParseDetail(refusal As AppCommandRefusal) As String
            If refusal Is Nothing Then Return "bad-value"
            Select Case refusal.Detail
                Case AppParseRefusalDetail.UnknownVerb : Return "unknown-verb"
                Case AppParseRefusalDetail.UnknownOption : Return "unknown-option"
                Case AppParseRefusalDetail.MissingValue : Return "missing-value"
                Case AppParseRefusalDetail.BadBool,
                     AppParseRefusalDetail.WrongKind,
                     AppParseRefusalDetail.RemoteOnlyArgument : Return "bad-value"
                Case AppParseRefusalDetail.MissingRequired : Return "missing-argument"
                Case AppParseRefusalDetail.ExtraValue : Return "extra-value"
                Case AppParseRefusalDetail.OneOfNotSatisfied
                    Return If(refusal.OneOfMatchedCount = 0, "missing-argument", "extra-value")
                Case AppParseRefusalDetail.ArgumentTooLarge : Return "argument-too-large"
                Case AppParseRefusalDetail.RequestTooLarge : Return "request-too-large"
                Case AppParseRefusalDetail.HostValidation
                    Return If(String.IsNullOrEmpty(refusal.HostCode), "bad-value", refusal.HostCode)
                Case Else : Return "bad-value"
            End Select
        End Function

        ''' <summary>Normalizes refusal token casing to match FMS wire snapshot expectations.</summary>
        Friend Function NormalizeOffendingWord(refusal As AppCommandRefusal) As String
            If refusal Is Nothing Then Return Nothing
            If refusal.Detail = AppParseRefusalDetail.OneOfNotSatisfied AndAlso refusal.OneOfMatchedCount > 1 Then
                Return Nothing
            End If
            Dim word As String = refusal.OffendingWord
            If word Is Nothing Then Return Nothing
            If refusal.Detail = AppParseRefusalDetail.UnknownVerb OrElse
               refusal.Detail = AppParseRefusalDetail.UnknownOption Then
                Return word.ToLowerInvariant()
            End If
            Return word
        End Function

        ''' <summary>Returns a new parsed command replacing <paramref name="optionName"/> with a trailing positional value.</summary>
        Friend Function InlineFileValue(parsed As AppParsedCommand, optionName As String, value As String) As AppParsedCommand
            If parsed Is Nothing Then Throw New ArgumentNullException(nameof(parsed))
            Dim raw As New List(Of String)(parsed.ArgumentsAfterVerb)
            Dim i As Integer = 0
            While i < raw.Count
                Dim token As String = If(raw(i), String.Empty)
                If token = "--" Then Exit While
                If String.Equals(token, "--" & optionName, StringComparison.OrdinalIgnoreCase) Then
                    raw.RemoveAt(i)
                    If i < raw.Count Then raw.RemoveAt(i)
                    Continue While
                End If
                If token.StartsWith("--" & optionName & "=", StringComparison.OrdinalIgnoreCase) Then
                    raw.RemoveAt(i)
                    Continue While
                End If
                i += 1
            End While
            If raw.IndexOf("--") < 0 Then raw.Add("--")
            raw.Add(value)
            Dim reparsed As AppCommandParseResult = AppCommandParser.ParseArguments(parsed.Command, raw, FmsParseOptions)
            If reparsed.IsParsed Then Return reparsed.Parsed

            Dim optionsCopy As New Dictionary(Of String, IReadOnlyList(Of String))(StringComparer.OrdinalIgnoreCase)
            For Each pair As KeyValuePair(Of String, IReadOnlyList(Of String)) In parsed.Options
                If Not String.Equals(pair.Key, optionName, StringComparison.OrdinalIgnoreCase) Then
                    optionsCopy(pair.Key) = pair.Value
                End If
            Next
            Dim valuesCopy As New List(Of String)(parsed.Values)
            valuesCopy.Add(value)
            Return AppHostFirstWordResult.Matched(
                parsed.Command, raw, optionsCopy, valuesCopy, parsed.Legacy, parsed.FromLaunchSpelling).Parsed
        End Function

        ''' <summary>Builds dispatch options with the standard refusal order and FMS legacy/forward hooks.</summary>
        Friend Function CreateDispatchOptions(restrictedAllowed As Boolean, busy As Boolean, receiverElevated As Boolean,
                                              Optional parseOptions As AppCommandParseOptions = Nothing) As AppDispatchOptions
            Return New AppDispatchOptions With {
                .RefusalOrder = AppDispatchOptions.StandardRefusalOrder,
                .ParseOptions = If(parseOptions, FmsParseOptions),
                .ReasonTable = FmsReasonTable,
                .ReplyCommandMode = AppReplyCommandMode.KnownVerbOnly,
                .RequiresRestrictedSetting = Function(v) Not v.IsSafe AndAlso Not v.IsNeverForwarded,
                .IsLegacySettingExempt = Function(v, req) req.Legacy AndAlso v.HasLegacyAlias,
                .IsElevationRefused = Function(ctx) receiverElevated AndAlso
                                                    Not (ctx.Caller.IsElevated.GetValueOrDefault(False) OrElse
                                                         (ctx.Request IsNot Nothing AndAlso GetCallerElevated(ctx.Request))),
                .AcceptsRestrictedCommands = Function(ctx) restrictedAllowed,
                .CheckBusy = Function(ctx) If(busy, AppBusyCheckResult.Busy(), AppBusyCheckResult.Ready)
            }
        End Function

        Friend ReadOnly FmsDispatchOptions As AppDispatchOptions = CreateDispatchOptions(False, False, False)

        Friend Function CreateRequestExtra(callerPid As Integer, callerElevated As Boolean, Optional issuedAtMs As Long = 0L) As AppJsonValue
            Dim extra As AppJsonValue = AppJsonValue.NewObject()
            extra.Add(ExtraCallerPid, AppJsonValue.Number(CLng(callerPid)))
            extra.Add(ExtraCallerElevated, AppJsonValue.Flag(callerElevated))
            If issuedAtMs > 0 Then
                extra.Add(ExtraIssuedAtMs, AppJsonValue.Number(issuedAtMs))
            End If
            Return extra
        End Function

        Friend Function CreateResponseExtra(Optional truncated As Boolean = False, Optional remoteMessage As String = Nothing) As AppJsonValue
            If Not truncated AndAlso remoteMessage Is Nothing Then Return Nothing
            Dim extra As AppJsonValue = AppJsonValue.NewObject()
            If truncated Then extra.Add(ExtraTruncated, AppJsonValue.Flag(True))
            If remoteMessage IsNot Nothing Then extra.Add(ExtraRemoteMessage, AppJsonValue.Text(remoteMessage))
            Return extra
        End Function

        Friend Function GetCallerPid(request As AppCommandRequest) As Integer
            If request Is Nothing Then Return 0
            Dim pid As Integer = GetInt(request.Extra, ExtraCallerPid, Integer.MinValue)
            If pid <> Integer.MinValue Then Return pid
            Return GetInt(request.Source, ExtraCallerPid, 0)
        End Function

        Friend Function GetCallerElevated(request As AppCommandRequest) As Boolean
            If request Is Nothing Then Return False
            Dim flagValue As AppJsonValue = If(request.Extra Is Nothing, Nothing, request.Extra.Find(ExtraCallerElevated))
            If flagValue Is Nothing AndAlso request.Source IsNot Nothing Then
                flagValue = request.Source.Find(ExtraCallerElevated)
            End If
            Dim result As Boolean = False
            If flagValue IsNot Nothing AndAlso flagValue.TryGetBoolean(result) Then Return result
            Return False
        End Function

        Friend Function GetIssuedAtMs(request As AppCommandRequest) As Long
            If request Is Nothing Then Return 0L
            Dim issued As Long = GetLong(request.Extra, ExtraIssuedAtMs, Long.MinValue)
            If issued <> Long.MinValue Then Return issued
            Return GetLong(request.Source, ExtraIssuedAtMs, 0L)
        End Function

        Friend Function GetTruncated(response As AppCommandResponse) As Boolean
            If response Is Nothing Then Return False
            Return GetBool(response.Extra, ExtraTruncated, False)
        End Function

        Friend Function GetRemoteMessage(response As AppCommandResponse) As String
            If response Is Nothing Then Return Nothing
            Return GetString(response.Extra, ExtraRemoteMessage)
        End Function

        Friend Function WriteRequestLine(request As AppCommandRequest) As String
            Return AppCommandLines.WriteRequest(request, FmsRequestLayout, Escaping)
        End Function

        Friend Function WriteResponseLine(response As AppCommandResponse) As String
            Return AppCommandLines.WriteReply(response, FmsResponseLayout, Escaping)
        End Function

        Friend Function WriteBoundedResponseLine(response As AppCommandResponse, tooLargeMessage As String) As String
            Return AppCommandLines.WriteBoundedReply(response, FmsResponseLayout, Escaping, tooLargeMessage)
        End Function

        ''' <summary>Reads a request wire line with FMS guards: schemaVersion &gt;= 1, non-null string[] args, origin forced to cli.</summary>
        Friend Function TryReadRequest(text As String, ByRef request As AppCommandRequest) As Boolean
            request = Nothing
            If text Is Nothing Then Return False
            Dim trimmed As String = text.TrimEnd(ControlChars.Lf, ControlChars.Cr)
            Dim reading As AppRequestReading = AppCommandLines.ReadRequest(trimmed)
            If reading.Fault <> AppRequestFault.None AndAlso reading.Fault <> AppRequestFault.NewerSchema Then
                Return False
            End If
            Dim req As AppCommandRequest = reading.Request
            If req Is Nothing Then Return False
            If Not req.SchemaVersion.HasValue OrElse req.SchemaVersion.Value < 1 Then Return False
            If String.IsNullOrEmpty(req.Command) OrElse String.IsNullOrEmpty(req.RequestId) Then Return False
            If req.Source IsNot Nothing Then
                Dim argsMember As AppJsonValue = req.Source.Find("args")
                If argsMember IsNot Nothing Then
                    If argsMember.Kind <> AppJsonKind.Array Then Return False
                    For Each item As AppJsonValue In argsMember.Items
                        If item.Kind <> AppJsonKind.String Then Return False
                    Next
                End If
            End If
            req.Origin = CommandOrigin.Cli
            req.Extra = CreateRequestExtra(GetCallerPid(req), GetCallerElevated(req), GetIssuedAtMs(req))
            request = req
            Return True
        End Function

        ''' <summary>Reads a response wire line with FMS guards: schemaVersion &gt;= 1, non-empty status, unknown exitCode normalized to Failed.</summary>
        Friend Function TryReadResponse(text As String, ByRef response As AppCommandResponse) As Boolean
            response = Nothing
            If text Is Nothing Then Return False
            Dim trimmed As String = text.TrimEnd(ControlChars.Lf, ControlChars.Cr)
            Dim reading As AppResponseReading = AppCommandLines.ReadResponse(trimmed)
            If (reading.Kind <> AppResponseKind.Reply AndAlso reading.Kind <> AppResponseKind.Incomplete) OrElse
               reading.Response Is Nothing Then
                Return False
            End If
            Dim resp As AppCommandResponse = reading.Response
            If Not resp.SchemaVersion.HasValue OrElse resp.SchemaVersion.Value < 1 Then Return False
            If String.IsNullOrEmpty(resp.Status) Then Return False
            If Not AppExitCode.IsKnown(resp.ExitCode) Then resp.ExitCode = AppExitCode.Failed
            response = resp
            Return True
        End Function

        ''' <summary>Tracks per-argument local-only metadata absent from <see cref="AppManifestArg"/>.</summary>
        Friend Function MarkLocalOnly(arg As AppManifestArg, Optional isLocalOnly As Boolean = True) As AppManifestArg
            If arg Is Nothing Then Return Nothing
            LocalOnlyFlags.Remove(arg)
            If isLocalOnly Then LocalOnlyFlags.Add(arg, LocalOnlyMarker)
            Return arg
        End Function

        Friend Function IsLocalOnly(arg As AppManifestArg) As Boolean
            If arg Is Nothing Then Return False
            Dim marker As Object = Nothing
            Return LocalOnlyFlags.TryGetValue(arg, marker)
        End Function

        ''' <summary>Assigns <see cref="AppManifestArg.ItemsKind"/> only when <see cref="AppManifestArg.Kind"/> is <c>array</c>.</summary>
        Friend Function SetArrayItemsKind(arg As AppManifestArg, itemKind As String) As AppManifestArg
            If arg Is Nothing Then Return Nothing
            If String.Equals(arg.Kind, AppArgumentKind.Array, StringComparison.Ordinal) AndAlso Not String.IsNullOrEmpty(itemKind) Then
                arg.ItemsKind = itemKind
            Else
                arg.ItemsKind = Nothing
            End If
            Return arg
        End Function

        ' ---------------------------------------------------------------------------------------------
        ' AppJsonValue VB helpers
        ' ---------------------------------------------------------------------------------------------

        Friend Function JsonObj() As AppJsonValue
            Return AppJsonValue.NewObject()
        End Function

        Friend Function JsonArr() As AppJsonValue
            Return AppJsonValue.NewArray()
        End Function

        Friend Function JsonStrings(items As IEnumerable(Of String)) As AppJsonValue
            Dim arr As AppJsonValue = AppJsonValue.NewArray()
            If items IsNot Nothing Then
                For Each item As String In items
                    arr.Add(AppJsonValue.Text(item))
                Next
            End If
            Return arr
        End Function

        Friend Function ToJsonLine(value As AppJsonValue) As String
            Return AppJson.Write(If(value, AppJsonValue.Null), Escaping)
        End Function

        Friend Function ToJsonIndented(value As AppJsonValue) As String
            Return AppJson.WriteIndented(If(value, AppJsonValue.Null), Escaping)
        End Function

        Friend Function GetString(obj As AppJsonValue, name As String) As String
            If obj Is Nothing Then Return Nothing
            Return obj.TextOf(name)
        End Function

        Friend Function GetInt(obj As AppJsonValue, name As String, fallback As Integer) As Integer
            If obj Is Nothing Then Return fallback
            Dim member As AppJsonValue = obj.Find(name)
            Dim result As Integer = 0
            If member IsNot Nothing AndAlso member.TryGetInt32(result) Then Return result
            Return fallback
        End Function

        Friend Function GetLong(obj As AppJsonValue, name As String, fallback As Long) As Long
            If obj Is Nothing Then Return fallback
            Dim member As AppJsonValue = obj.Find(name)
            Dim result As Long = 0L
            If member IsNot Nothing AndAlso member.TryGetInt64(result) Then Return result
            Return fallback
        End Function

        Friend Function GetBool(obj As AppJsonValue, name As String, fallback As Boolean) As Boolean
            If obj Is Nothing Then Return fallback
            Dim member As AppJsonValue = obj.Find(name)
            Dim result As Boolean = False
            If member IsNot Nothing AndAlso member.TryGetBoolean(result) Then Return result
            Return fallback
        End Function

        Friend Function GetObject(obj As AppJsonValue, name As String) As AppJsonValue
            If obj Is Nothing Then Return Nothing
            Dim member As AppJsonValue = obj.Find(name)
            If member IsNot Nothing AndAlso member.Kind = AppJsonKind.Object Then Return member
            Return Nothing
        End Function

        Friend Function GetArray(obj As AppJsonValue, name As String) As AppJsonValue
            If obj Is Nothing Then Return Nothing
            Dim member As AppJsonValue = obj.Find(name)
            If member IsNot Nothing AndAlso member.Kind = AppJsonKind.Array Then Return member
            Return Nothing
        End Function

        ''' <summary>Converts a plain member value - what <c>Sza.ScheduledKit</c> answers with: text, flag, number or a
        ''' list of those - to <see cref="AppJsonValue"/>.</summary>
        Friend Function FromPlainValue(value As Object) As AppJsonValue
            If value Is Nothing Then Return AppJsonValue.Null
            If TypeOf value Is AppJsonValue Then Return DirectCast(value, AppJsonValue)
            If TypeOf value Is String Then Return AppJsonValue.Text(DirectCast(value, String))
            If TypeOf value Is Boolean Then Return AppJsonValue.Flag(DirectCast(value, Boolean))
            If TypeOf value Is Integer Then Return AppJsonValue.Number(CLng(DirectCast(value, Integer)))
            If TypeOf value Is Long Then Return AppJsonValue.Number(DirectCast(value, Long))
            If TypeOf value Is Double Then Return AppJsonValue.Number(DirectCast(value, Double))
            If TypeOf value Is IEnumerable(Of Object) Then
                Dim arr As AppJsonValue = AppJsonValue.NewArray()
                For Each item As Object In DirectCast(value, IEnumerable(Of Object))
                    arr.Add(FromPlainValue(item))
                Next
                Return arr
            End If
            Throw New ArgumentException("not a JSON value: " & value.GetType().Name)
        End Function

        ' ---------------------------------------------------------------------------------------------
        ' Shared Sza.AppCommandsKit helpers (FMSWIN-1587)
        ' ---------------------------------------------------------------------------------------------

        ''' <summary>Milliseconds of the machine's monotonic counter, which every process reads alike; a change of the
        ''' wall clock does not move it.</summary>
        Friend Function MonotonicMs() As Long
            Return CLng(Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000.0))
        End Function

        ''' <summary>Creates a <c>done</c> response with optional data, canonical verb name, truncation flag, and remote message.</summary>
        Friend Function DoneResponse(requestId As String, message As String,
                                      Optional data As AppJsonValue = Nothing,
                                      Optional command As String = Nothing,
                                      Optional truncated As Boolean = False,
                                      Optional remoteMessage As String = Nothing) As AppCommandResponse
            Dim response As AppCommandResponse = AppCommandResponse.Done(If(requestId, String.Empty), message, data)
            response.Command = command
            response.Extra = CreateResponseExtra(truncated, remoteMessage)
            Return response
        End Function

        ''' <summary>Creates a refusal, busy, or failure response following <see cref="FmsReasonTable"/>.</summary>
        Friend Function ReasonResponse(requestId As String, reason As String, message As String,
                                        Optional data As AppJsonValue = Nothing,
                                        Optional command As String = Nothing,
                                        Optional remoteMessage As String = Nothing) As AppCommandResponse
            Dim response As AppCommandResponse = AppCommandResponse.ForReason(FmsReasonTable, If(requestId, String.Empty), reason, message)
            response.Command = command
            response.Data = data
            response.Extra = CreateResponseExtra(False, remoteMessage)
            Return response
        End Function

        ''' <summary>Item I.3: the answer belongs to the request when its <c>requestId</c> matches the request's own.</summary>
        Friend Function IsAnswerTo(response As AppCommandResponse, expectedRequestId As String) As Boolean
            If response Is Nothing Then Return False
            Return Not String.IsNullOrEmpty(response.RequestId) AndAlso
                   String.Equals(response.RequestId, expectedRequestId, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>Item Y.1: True when the window thread takes the request after the delivery bound has passed since it was issued.</summary>
        Friend Function IsPastDelivery(request As AppCommandRequest, nowMs As Long) As Boolean
            If request Is Nothing Then Return False
            Dim issuedAt As Long = GetIssuedAtMs(request)
            Return issuedAt > 0 AndAlso nowMs - issuedAt > CommandBounds.DeliveryMs
        End Function

        ''' <summary>Item I.3: checks whether an unreadable request line owes a refused reply into a validated reply file.</summary>
        Friend Function TryAnswerUnreadable(text As String, productFolder As String,
                                            ByRef replyPath As String, ByRef reason As String) As Boolean
            replyPath = Nothing
            reason = Nothing
            If String.IsNullOrEmpty(text) Then Return False
            Dim root As AppJsonValue = Nothing
            If Not AppJson.TryParse(text.TrimEnd(ControlChars.Lf, ControlChars.Cr), root) OrElse root.Kind <> AppJsonKind.Object Then
                Return False
            End If
            Dim candidate As String = root.TextOf("replyPath")
            If Not CommandFiles.IsValidReplyFile(productFolder, candidate) Then Return False
            replyPath = candidate
            reason = If(AppCommandBounds.LineFits(text), AppCommandReason.BadArgument, AppCommandReason.TooLarge)
            Return True
        End Function

        ''' <summary>Rule 13 and items C and F: whether a verb is admitted by the risk-class setting and legacy alias rule.</summary>
        Friend Function IsAdmittedByRisk(command As AppManifestCommand, legacy As Boolean, restrictedAllowed As Boolean) As Boolean
            If command Is Nothing Then Return False
            If Not FmsDispatchOptions.RequiresRestrictedSetting.Invoke(command) Then Return True
            Dim dummyReq As New AppCommandRequest With {.Legacy = legacy}
            If FmsDispatchOptions.IsLegacySettingExempt.Invoke(command, dummyReq) Then Return True
            Return restrictedAllowed
        End Function

        ''' <summary>Rule 16: the log line of an accepted command with argument values redacted to counts.</summary>
        Friend Function DescribeForLog(request As AppCommandRequest, outcome As AppCommandResponse) As String
            Dim names As New List(Of String)()
            Dim values As Integer = 0
            If request IsNot Nothing AndAlso request.Args IsNot Nothing Then
                For Each a As String In request.Args
                    If a IsNot Nothing AndAlso a.StartsWith("--", StringComparison.Ordinal) AndAlso a.Length > 2 Then
                        Dim body As String = a.Substring(2)
                        Dim eq As Integer = body.IndexOf("="c)
                        If eq >= 0 Then
                            body = body.Substring(0, eq)
                            values += 1
                        End If
                        names.Add("--" & If(AppCommandManifest.IsVerbWord(body), body.ToLowerInvariant(), "?"))
                    Else
                        values += 1
                    End If
                Next
            End If
            Dim rawCmd As String = If(request Is Nothing OrElse request.Command Is Nothing, String.Empty, request.Command)
            Dim verb As String = If(AppCommandManifest.IsVerbWord(rawCmd.Replace(" "c, "-"c)), rawCmd.ToLowerInvariant(), "?")
            Dim isLegacy As Boolean = request IsNot Nothing AndAlso request.Legacy
            Dim callerPid As Integer = GetCallerPid(request)
            Return "App command: " & verb &
                   " | origin=" & CommandOrigin.Cli & If(isLegacy, " legacy", String.Empty) &
                   " | caller=" & callerPid.ToString(CultureInfo.InvariantCulture) &
                   " | outcome=" & If(outcome Is Nothing, "?", outcome.Status & If(outcome.Reason IsNot Nothing, "/" & outcome.Reason, String.Empty)) &
                   " | options=" & If(names.Count = 0, "-", String.Join(",", names.ToArray())) &
                   " | values=" & values.ToString(CultureInfo.InvariantCulture) & " redacted"
        End Function

        ''' <summary>The readable list <c>commands</c> prints without <c>--json</c>; developer verbs only with <paramref name="includeDeveloper"/>.</summary>
        Friend Function ToReadableList(manifest As AppCommandManifest, Optional includeDeveloper As Boolean = False) As String
            If manifest Is Nothing Then Return String.Empty
            Dim sb As New StringBuilder()
            sb.Append(manifest.Product).Append(" - ").Append(manifest.Exe).Append(", command set ").Append(manifest.CliVersion).Append(ControlChars.Lf)
            For Each c As AppManifestCommand In manifest.Commands
                If c.IsForDeveloper AndAlso Not includeDeveloper Then Continue For
                sb.Append("  ").Append(c.Synopsis).Append(ControlChars.Lf)
                sb.Append("      ").Append(c.Summary).Append(ControlChars.Lf)
            Next
            Return sb.ToString()
        End Function

        ''' <summary>The completion bound of rule 8, clamped to what the contract allows.</summary>
        Friend Function CompletionMs(command As AppManifestCommand) As Integer
            Dim timeout As Integer = If(command Is Nothing, CommandBounds.DefaultCompletionMs, command.EffectiveTimeoutMs)
            If timeout <= 0 Then Return CommandBounds.DefaultCompletionMs
            Return Math.Min(timeout, CommandBounds.MaxCompletionMs)
        End Function

    End Module

End Namespace
