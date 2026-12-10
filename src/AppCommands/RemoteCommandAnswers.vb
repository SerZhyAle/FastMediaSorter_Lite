#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text.Json

Namespace AppCommands

    ''' <summary>Pure: a reply of the executor as the answer of the remote protocol (APP-COMMANDS rules 11 and 12, REMOTE-CONTROL rule 13).</summary>
    Friend NotInheritable Class RemoteCommandAnswers

        Private Sub New()
        End Sub

        Friend Const FailedMessage As String = "The verb failed."

        ''' <summary>done/0 with the reply's data, accepted/0, busy/11, a refusal by its reason, a failure by its reason. The local
        ''' message is dropped. REMOTE-CONTROL 0.12 rule 27 (FMSWIN-0630): a reply that cut its data to the payload bound
        ''' (`device exec`'s combined output) carries <c>truncated: true</c>.</summary>
        Friend Shared Function FromResponse(response As CommandResponse) As RemoteControlAnswer
            If response Is Nothing Then Return RemoteControlAnswer.Failed(Nothing, FailedMessage)
            Select Case response.Status
                Case CommandStatus.Done
                    Return RemoteControlAnswer.Done(If(response.Data Is Nothing, Nothing, CommandJson.ToLine(response.Data)), response.Truncated)
                Case CommandStatus.Accepted
                    Return RemoteControlAnswer.Accepted()
                Case CommandStatus.Busy
                    Return FromReason(CommandReasons.Busy)
                Case Else
                    Return FromReason(response.Reason)
            End Select
        End Function

        ''' <summary>The answer for a reason token of APP-COMMANDS rule 12: refused/12 not-permitted for switch-off and elevation, refused/10 for a bad verb or
        ''' argument, refused/2 for schema, busy/11 for busy and not-running, otherwise failed with the reason's own exit.</summary>
        Friend Shared Function FromReason(reason As String) As RemoteControlAnswer
            Select Case reason
                Case CommandReasons.Busy, CommandReasons.NotRunning
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
                Case CommandReasons.BadArgument
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)
                Case CommandReasons.UnknownVerb
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)
                Case CommandReasons.TooLarge
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.TooLarge)
                Case CommandReasons.Schema
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Schema)
                Case CommandReasons.SwitchOff, CommandReasons.Elevation
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
                Case CommandReasons.PowerCancelled
                    ' REMOTE-CONTROL 0.11 rule 22: the countdown was cancelled, nothing ran (FMSWIN-0625)
                    Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.PowerCancelled)
                Case Else
                    Return RemoteControlAnswer.Failed(reason, FailedMessage, CommandReasons.ExitOf(reason))
            End Select
        End Function

        ''' <summary>The members of the request's args object as command-line words: a true bool is <c>--name</c>, a false one is absent, a string or number is
        ''' <c>--name value</c>. False for anything that is not a flat object of such members (the verb then answers bad-argument).</summary>
        Friend Shared Function TryArgWords(argsJson As String, words As List(Of String)) As Boolean
            If String.IsNullOrWhiteSpace(argsJson) Then Return True
            Try
                Using doc As JsonDocument = JsonDocument.Parse(argsJson)
                    If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return False
                    For Each member As JsonProperty In doc.RootElement.EnumerateObject()
                        Select Case member.Value.ValueKind
                            Case JsonValueKind.True
                                words.Add("--" & member.Name)
                            Case JsonValueKind.False
                                ' an option that is off is simply absent
                            Case JsonValueKind.String
                                words.Add("--" & member.Name)
                                words.Add(If(member.Value.GetString(), String.Empty))
                            Case JsonValueKind.Number
                                words.Add("--" & member.Name)
                                words.Add(member.Value.GetRawText())
                            Case Else
                                Return False
                        End Select
                    Next
                End Using
            Catch ex As JsonException
                Return False
            End Try
            Return True
        End Function

    End Class
End Namespace
#End If
