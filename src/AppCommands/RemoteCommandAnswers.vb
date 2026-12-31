#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text.Json
Imports Sza.AppCommandsKit

Namespace AppCommands

    ''' <summary>Pure: a reply of the executor as the answer of the remote protocol (APP-COMMANDS rules 11 and 12, REMOTE-CONTROL rule 13).</summary>
    Friend NotInheritable Class RemoteCommandAnswers

        Private Sub New()
        End Sub

        Friend Const FailedMessage As String = "The verb failed."

        ''' <summary>done/0 with the reply's data, accepted/0, busy/11, a refusal by its reason, a failure by its reason. The local
        ''' message is dropped. REMOTE-CONTROL 0.12 rule 27 (FMSWIN-0630): a reply that cut its data to the payload bound
        ''' (`device exec`'s combined output) carries <c>truncated: true</c>.</summary>
        Friend Shared Function FromResponse(response As AppCommandResponse) As RemoteControlAnswer
            If response Is Nothing Then Return RemoteControlAnswer.Failed(Nothing, FailedMessage)
            Dim rawRemoteMsg As String = AppCommandsProtocol.GetRemoteMessage(response)
            Dim remoteMsg As String = If(String.IsNullOrWhiteSpace(rawRemoteMsg), Nothing, rawRemoteMsg)
            Dim truncated As Boolean = AppCommandsProtocol.GetTruncated(response)
            Select Case response.Status
                Case AppCommandStatus.Done
                    Return RemoteControlAnswer.Done(If(response.Data Is Nothing, Nothing, AppCommandsProtocol.ToJsonLine(response.Data)), truncated, remoteMsg)
                Case AppCommandStatus.Accepted
                    Dim dataJson As String = If(response.Data Is Nothing, Nothing, AppCommandsProtocol.ToJsonLine(response.Data))
                    Return RemoteControlAnswer.Accepted(dataJson, remoteMsg)
                Case AppCommandStatus.Busy
                    Return FromReason(AppCommandReason.Busy)
                Case AppCommandStatus.Failed
                    Dim baseAnswer As RemoteControlAnswer = FromReason(response.Reason)
                    If baseAnswer.Status = RemoteControlStatus.Failed AndAlso
                       (response.Data IsNot Nothing OrElse remoteMsg IsNot Nothing) Then
                        Dim dataJson As String = If(response.Data Is Nothing, Nothing, AppCommandsProtocol.ToJsonLine(response.Data))
                        Dim failedMsg As String = If(remoteMsg, baseAnswer.Message)
                        Return RemoteControlAnswer.Failed(baseAnswer.Reason, failedMsg, baseAnswer.ExitCode, dataJson)
                    End If
                    Return baseAnswer
                Case Else
                    If String.Equals(response.Status, AppCommandStatus.Refused, StringComparison.Ordinal) AndAlso
                       RemoteControlPeerCopyReasons.IsKnown(response.Reason) Then
                        Dim dataJson As String = If(response.Data Is Nothing, Nothing, AppCommandsProtocol.ToJsonLine(response.Data))
                        Dim refusedMsg As String = If(remoteMsg, FailedMessage)
                        Return RemoteControlAnswer.Create(RemoteControlStatus.Refused, response.ExitCode, response.Reason, refusedMsg, dataJson)
                    End If
                    Return FromReason(response.Reason)
            End Select
        End Function

        ''' <summary>The answer for a reason token of APP-COMMANDS rule 12: refused/12 not-permitted for switch-off and elevation, refused/10 for a bad verb or
        ''' argument, refused/2 for schema, busy/11 for busy and not-running, otherwise failed with the reason's own exit.</summary>
        Friend Shared Function FromReason(reason As String) As RemoteControlAnswer
            Select Case reason
                Case AppCommandReason.Busy, AppCommandReason.NotRunning
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
                Case AppCommandReason.BadArgument
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
                Case AppCommandReason.UnknownVerb
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
                Case AppCommandReason.TooLarge
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.TooLarge)
                Case AppCommandReason.Schema
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Schema)
                Case AppCommandReason.SwitchOff, AppCommandReason.Elevation
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
                Case AppCommandsProtocol.PowerCancelledReason
                    ' REMOTE-CONTROL 0.11 rule 22: the countdown was cancelled, nothing ran (FMSWIN-0625)
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.PowerCancelled)
                Case Else
                    Return RemoteControlAnswer.Failed(reason, FailedMessage, AppCommandsProtocol.FmsReasonTable.Resolve(reason).ExitCode)
            End Select
        End Function

        ''' <summary>True when a remote verb is refused with <c>not-permitted</c> on an elevated Windows target
        ''' (APP-COMMANDS rule 12 / REMOTE-CONTROL rule 27): every host-dispatched verb and <c>device exec</c>.
        ''' <c>commands</c>, <c>version</c>, and the non-exec OS <c>device *</c> verbs do not touch an elevated host or shell.</summary>
        Friend Shared Function IsBlockedWhenElevated(verbName As String) As Boolean
            If String.IsNullOrWhiteSpace(verbName) Then Return False
            If String.Equals(verbName, "commands", StringComparison.Ordinal) OrElse
               String.Equals(verbName, "version", StringComparison.Ordinal) Then
                Return False
            End If
            If String.Equals(verbName, "device exec", StringComparison.Ordinal) Then Return True
            Return Not DeviceVerbRows.IsDeviceVerb(verbName)
        End Function

        ''' <summary>Wraps a per-command <c>remote.access</c> lookup so an elevated Windows target reports <c>no-access</c>
        ''' for every verb it refuses on execution, keeping advertised capabilities aligned with runtime policy.</summary>
        Friend Shared Function ApplyElevationPolicy(accessOf As Func(Of String, String), isElevated As Boolean) As Func(Of String, String)
            If accessOf Is Nothing OrElse Not isElevated Then Return accessOf
            Return Function(verbName As String) As String
                       If IsBlockedWhenElevated(verbName) Then Return RemoteControlGrantLevels.Token(RemoteControlGrantLevel.NoAccess)
                       Return accessOf.Invoke(verbName)
                   End Function
        End Function

        ''' <summary>The members of the request's args object as command-line words, always <c>--name=value</c>: a bool is said in both
        ''' states, because <c>mute: false</c> is a request of its own and not the same as no <c>mute</c>, and a text that begins with
        ''' <c>--</c> stays a value. False for anything that is not a flat object of such members (the verb then answers bad-argument).</summary>
        Friend Shared Function TryArgWords(argsJson As String, words As List(Of String)) As Boolean
            Return TryArgWords(argsJson, DirectCast(Nothing, AppManifestCommand), words)
        End Function

        ''' <summary>Maps a remote JSON <c>args</c> object into CLI tokens for <paramref name="spec"/>. Named options become
        ''' <c>--name=value</c>; positional arguments (FMSWIN-0726: e.g. <c>open</c>, <c>share add</c>, <c>share remove</c>,
        ''' <c>broadcast stop</c>, <c>schedule remove</c>, <c>schedule run</c>) are placed after <c>--</c> in positional order so
        ''' values starting with <c>-</c> stay values and never become options. Remote <c>Kind="array"</c> string arguments
        ''' serialize as a single JSON array string option for <see cref="AppCommandParser"/> with <c>AllowRemoteArrayKind=True</c>.</summary>
        Friend Shared Function TryArgWords(argsJson As String, spec As AppManifestCommand, words As List(Of String)) As Boolean
            If String.IsNullOrWhiteSpace(argsJson) Then Return True
            Try
                Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                    If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return False
                    If spec Is Nothing Then
                        For Each member As JsonProperty In doc.RootElement.EnumerateObject()
                            If member.Name.Contains("="c) Then Return False
                            Dim value As String = Nothing
                            If Not TryScalarValue(member.Value, value) Then Return False
                            words.Add("--" & member.Name & "=" & value)
                        Next
                        Return True
                    End If

                    Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                    Dim positionals As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                    For Each member As JsonProperty In doc.RootElement.EnumerateObject()
                        If member.Name.Contains("="c) Then Return False
                        If Not seen.Add(member.Name) Then Return False
                        Dim arg As AppManifestArg = spec.FindArg(member.Name)
                        If arg Is Nothing Then Return False
                        If String.Equals(arg.Kind, AppArgumentKind.Array, StringComparison.Ordinal) Then
                            ' APP-COMMANDS 0.17 item AQ / REMOTE-CONTROL 0.38 rule 7: remote-only flat string arrays.
                            If spec.Remote Is Nothing OrElse arg.Positional OrElse Not String.Equals(arg.ItemsKind, AppArgumentKind.String, StringComparison.Ordinal) Then Return False
                            If member.Value.ValueKind <> JsonValueKind.Array Then Return False
                            Dim arr As AppJsonValue = AppJsonValue.NewArray()
                            For Each elem As JsonElement In member.Value.EnumerateArray()
                                If elem.ValueKind <> JsonValueKind.String Then Return False
                                Dim itemText As String = elem.GetString()
                                If itemText Is Nothing Then Return False
                                arr.Add(AppJsonValue.Text(itemText))
                            Next
                            words.Add("--" & member.Name & "=" & AppCommandsProtocol.ToJsonLine(arr))
                        Else
                            Dim value As String = Nothing
                            If Not TryScalarValue(member.Value, value) Then Return False
                            If arg.Positional Then
                                positionals(arg.Name) = value
                            Else
                                words.Add("--" & member.Name & "=" & value)
                            End If
                        End If
                    Next
                    If positionals.Count > 0 Then
                        Dim ordered As New List(Of String)()
                        Dim missingBefore As Boolean = False
                        For Each a As AppManifestArg In spec.PositionalArgs()
                            Dim value As String = Nothing
                            If positionals.TryGetValue(a.Name, value) Then
                                If missingBefore Then Return False
                                ordered.Add(value)
                            Else
                                missingBefore = True
                            End If
                        Next
                        If ordered.Count > 0 Then
                            words.Add("--")
                            words.AddRange(ordered)
                        End If
                    End If
                End Using
            Catch ex As JsonException
                Return False
            End Try
            Return True
        End Function

        Private Shared Function TryScalarValue(element As JsonElement, ByRef value As String) As Boolean
            Select Case element.ValueKind
                Case JsonValueKind.True
                    value = "true"
                    Return True
                Case JsonValueKind.False
                    value = "false"
                    Return True
                Case JsonValueKind.String
                    value = If(element.GetString(), String.Empty)
                    Return True
                Case JsonValueKind.Number
                    value = element.GetRawText()
                    Return True
                Case Else
                    value = Nothing
                    Return False
            End Select
        End Function

    End Class
End Namespace
#End If
