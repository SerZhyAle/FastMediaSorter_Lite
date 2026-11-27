Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The result of asking another device of the account to play the live broadcast: <see cref="Sentence"/> is the one line the
''' window shows either way (who it plays on, or why it does not).</summary>
Friend NotInheritable Class LiveCastResult
    Friend Property Ok As Boolean
    Friend Property Sentence As String = ""
End Class

''' <summary>The cast of the live broadcast to another device of the same account (FMSWIN-0393 stage 16-A1b, structure/sm-broadcasts.md
''' 10.3). The receiver lives in <see cref="LiveSessionState"/>. No UI type; events are raised through <see cref="LiveBroadcastSession"/>.</summary>
Friend NotInheritable Class LiveCastFlow

    Private Sub New()
    End Sub

    ''' <summary>The devices that can play this broadcast. Casting goes to another device of the SAME account through the exchange, like the
    ''' directory record, so it is the one place that reads the record descriptor.</summary>
    Friend Shared Function Candidates(agent As ExchangeDeviceAgent, state As LiveProducerState) As List(Of ExchangeDeviceRecord)
        Return agent.GetCastCandidates(state.Mode, If(String.IsNullOrEmpty(state.RecordDescriptorJson), state.DescriptorJson, state.RecordDescriptorJson))
    End Function

    ''' <summary>Asks the receiver to play. Never throws: any failure is the generic sentence.</summary>
    Friend Shared Async Function StartAsync(broadcastId As String, receiverDeviceId As String, receiverName As String) As Task(Of LiveCastResult)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return New LiveCastResult With {.Ok = False, .Sentence = Localization.T("Не удалось воспроизвести.")}
        Try
            Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(10))
                Dim result As Tuple(Of Boolean, String) = Await agent.CastAsync(broadcastId, receiverDeviceId, cts.Token)
                If result.Item1 Then
                    Dim state As LiveSessionState = LiveSessionState.Current
                    state.CastReceiverId = receiverDeviceId
                    state.CastReceiverName = receiverName
                    LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
                    Return New LiveCastResult With {.Ok = True, .Sentence = Localization.TF("Воспроизводится на: {0}", receiverName)}
                End If
                Dim reasonText As String
                Select Case If(result.Item2, "").ToLowerInvariant()
                    Case "declined"
                        reasonText = Localization.T("Отклонено")
                    Case "unsupported"
                        reasonText = Localization.T("Не поддерживается")
                    Case "unavailable"
                        reasonText = Localization.T("Недоступно")
                    Case "timeout"
                        reasonText = Localization.T("Таймаут")
                    Case Else
                        reasonText = Localization.T("Не удалось воспроизвести.")
                End Select
                Return New LiveCastResult With {.Ok = False, .Sentence = reasonText}
            End Using
        Catch
            Return New LiveCastResult With {.Ok = False, .Sentence = Localization.T("Не удалось воспроизвести.")}
        End Try
    End Function

    ''' <summary>The person stops the playback on the receiver: the receiver is forgotten first, then the receiver is told.</summary>
    Friend Shared Async Function StopAsync() As Task
        Dim state As LiveSessionState = LiveSessionState.Current
        Dim receiverId As String = state.CastReceiverId
        Dim broadcastId As String = LiveBroadcastHost.Controller().State.BroadcastId
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        state.CastReceiverId = ""
        state.CastReceiverName = ""
        LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
        If agent IsNot Nothing AndAlso Not String.IsNullOrEmpty(receiverId) AndAlso Not String.IsNullOrEmpty(broadcastId) Then
            Await agent.CastStopAsync(broadcastId, receiverId, CancellationToken.None)
        End If
    End Function

    ''' <summary>The broadcast ends: a cast that was playing it is told to stop, fire and forget, errors swallowed.</summary>
    Friend Shared Sub StopIfAny(broadcastId As String)
        Dim state As LiveSessionState = LiveSessionState.Current
        If String.IsNullOrEmpty(state.CastReceiverId) Then Return
        Dim receiverId As String = state.CastReceiverId
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing AndAlso Not String.IsNullOrEmpty(broadcastId) Then
            Try
                Task.Run(Function() agent.CastStopAsync(broadcastId, receiverId, CancellationToken.None))
            Catch
            End Try
        End If
        state.CastReceiverId = ""
        state.CastReceiverName = ""
        LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
    End Sub

End Class
