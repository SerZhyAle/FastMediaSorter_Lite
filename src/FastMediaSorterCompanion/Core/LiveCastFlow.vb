Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The result of asking another device of the account to play the live broadcast: <see cref="Sentence"/> is the one line the
''' window shows either way (who it plays on, or why it does not).</summary>
Friend NotInheritable Class LiveCastResult
    Friend Property Ok As Boolean
    Friend Property Sentence As String = ""
End Class

''' <summary>One live broadcast available to cast (either this PC's own broadcast or another device's broadcast from the account directory).</summary>
Friend NotInheritable Class LiveCastTarget
    Friend Property BroadcastId As String = ""
    Friend Property DeviceId As String = ""
    Friend Property DeviceName As String = ""
    Friend Property Product As String = ""
    Friend Property Title As String = ""
    Friend Property Mode As String = ""
    Friend Property DescriptorJson As String = ""
    Friend Property IsOwn As Boolean
    Friend Property OwnState As LiveProducerState
End Class

''' <summary>The cast of a live broadcast to another device of the same account (FMSWIN-0393 stage 16-A1b, FMSWIN-0885, structure/sm-broadcasts.md
''' 10.3). The receiver lives in <see cref="LiveSessionState"/>. No UI type; events are raised through <see cref="LiveBroadcastSession"/>.</summary>
Friend NotInheritable Class LiveCastFlow

    ''' <summary>Honors server cast.DefaultTimeout (60 s, DEVICE-EXCHANGE item R) with a 5 s transport/sweep grace margin.</summary>
    Friend Shared ReadOnly CastAnswerTimeout As TimeSpan = TimeSpan.FromSeconds(65)

    Private Sub New()
    End Sub

    ''' <summary>Extracts the nested <c>descriptor</c> JSON object from a directory broadcast record.</summary>
    Friend Shared Function ExtractDescriptorJson(broadcastRaw As String) As String
        If String.IsNullOrWhiteSpace(broadcastRaw) Then Return ""
        Try
            Using doc As JsonDocument = JsonDocument.Parse(broadcastRaw)
                If doc.RootElement.ValueKind <> JsonValueKind.Object Then Return ""
                Dim descEl As JsonElement = Nothing
                If doc.RootElement.TryGetProperty("descriptor", descEl) AndAlso descEl.ValueKind = JsonValueKind.Object Then
                    Return descEl.GetRawText()
                End If
            End Using
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>Lists all broadcasts in the account available to cast (this PC's own running broadcast first, then other account broadcasts).</summary>
    Friend Shared Function AvailableBroadcasts(agent As ExchangeDeviceAgent, ownState As LiveProducerState) As List(Of LiveCastTarget)
        If agent Is Nothing Then Return New List(Of LiveCastTarget)()
        Dim snapshot As ExchangeDirectorySnapshot = agent.GetFullDirectory()
        Dim ownDeviceId As String = If(agent.GetStatus()?.DeviceId, "")
        Return BuildBroadcastTargets(snapshot, ownDeviceId, ownState)
    End Function

    ''' <summary>Pure builder of cast targets from a directory snapshot and optional local producer state.</summary>
    Friend Shared Function BuildBroadcastTargets(snapshot As ExchangeDirectorySnapshot, ownDeviceId As String, ownState As LiveProducerState) As List(Of LiveCastTarget)
        Dim result As New List(Of LiveCastTarget)()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)

        If ownState IsNot Nothing AndAlso ownState.Running AndAlso Not String.IsNullOrEmpty(ownState.BroadcastId) Then
            seen.Add(ownState.BroadcastId)
            Dim ownTitle As String = ownState.DisplayTitle()
            result.Add(New LiveCastTarget With {
                .BroadcastId = ownState.BroadcastId,
                .DeviceId = If(ownDeviceId, ""),
                .DeviceName = Localization.T("Этот компьютер"),
                .Product = "fms-windows",
                .Title = If(Not String.IsNullOrWhiteSpace(ownTitle), ownTitle, ownState.BroadcastId),
                .Mode = If(ownState.Mode, ""),
                .DescriptorJson = "",
                .IsOwn = True,
                .OwnState = ownState
            })
        End If

        If snapshot IsNot Nothing AndAlso snapshot.Broadcasts IsNot Nothing Then
            For Each b As ExchangeBroadcastRecord In snapshot.Broadcasts
                If b Is Nothing OrElse String.IsNullOrEmpty(b.BroadcastId) OrElse seen.Contains(b.BroadcastId) Then Continue For
                seen.Add(b.BroadcastId)
                Dim devName As String = ExchangeCastOffer.ResolveDeviceName(snapshot.Devices, b.DeviceId)
                If String.IsNullOrWhiteSpace(devName) Then
                    devName = If(Not String.IsNullOrEmpty(b.DeviceId), b.DeviceId, Localization.T("Устройство"))
                End If
                Dim devProduct As String = ""
                If snapshot.Devices IsNot Nothing Then
                    Dim devRec As ExchangeDeviceRecord = snapshot.Devices.FirstOrDefault(
                        Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, b.DeviceId, StringComparison.Ordinal))
                    If devRec IsNot Nothing Then devProduct = If(devRec.Product, "")
                End If
                Dim title As String = If(Not String.IsNullOrWhiteSpace(b.Title), b.Title.Trim(), devName)
                result.Add(New LiveCastTarget With {
                    .BroadcastId = b.BroadcastId,
                    .DeviceId = If(b.DeviceId, ""),
                    .DeviceName = devName,
                    .Product = devProduct,
                    .Title = title,
                    .Mode = If(b.Mode, ""),
                    .DescriptorJson = ExtractDescriptorJson(b.Raw),
                    .IsOwn = False,
                    .OwnState = Nothing
                })
            Next
        End If

        Return result
    End Function

    ''' <summary>The devices that can play this broadcast. Casting goes to another device of the SAME account through the exchange, like the
    ''' directory record, so it is the one place that reads the record descriptor.</summary>
    Friend Shared Function Candidates(agent As ExchangeDeviceAgent, state As LiveProducerState) As List(Of ExchangeDeviceRecord)
        Return agent.GetCastCandidates(state.Mode, If(String.IsNullOrEmpty(state.RecordDescriptorJson), state.DescriptorJson, state.RecordDescriptorJson))
    End Function

    ''' <summary>The devices that can play a selected account broadcast target (own or third-party).</summary>
    Friend Shared Function Candidates(agent As ExchangeDeviceAgent, target As LiveCastTarget) As List(Of ExchangeDeviceRecord)
        If agent Is Nothing OrElse target Is Nothing Then Return New List(Of ExchangeDeviceRecord)()
        If target.OwnState IsNot Nothing Then Return Candidates(agent, target.OwnState)
        Return agent.GetCastCandidates(target.Mode, target.DescriptorJson)
    End Function

    ''' <summary>Human-readable kind label for a broadcast mode in the broadcast picker.</summary>
    Friend Shared Function ModeDisplayText(mode As String) As String
        Select Case If(mode, "").Trim().ToUpperInvariant()
            Case "AUDIO_ONLY" : Return Localization.T("Звук")
            Case "VIDEO_AUDIO" : Return Localization.T("Видео и звук")
            Case "VIDEO_ONLY" : Return Localization.T("Видео без звука")
            Case Else : Return Localization.T("Живая трансляция")
        End Select
    End Function

    ''' <summary>Maps a wire or cast-result refusal reason to the plain localized sentence of DEVICE-EXCHANGE item CZ.</summary>
    Friend Shared Function RefusalSentence(reason As String) As String
        If String.IsNullOrWhiteSpace(reason) Then Return Localization.T("Не удалось воспроизвести.")
        Dim castMsg As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfCast(reason)
        If Not Object.ReferenceEquals(castMsg, ConnectionDiagnosisMessages.Refused) Then
            Return ConnectionDiagnosisLocalization.GetMessageText(castMsg.Code)
        End If
        Dim wireMsg As ConnectionDiagnosisMessage = ConnectionDiagnosisMessages.OfWire(reason)
        If Not Object.ReferenceEquals(wireMsg, ConnectionDiagnosisMessages.Refused) Then
            Return ConnectionDiagnosisLocalization.GetMessageText(wireMsg.Code)
        End If
        Return Localization.T("Не удалось воспроизвести.")
    End Function

    ''' <summary>Asks the receiver to play. Never throws: any failure is a plain localized sentence (or empty on user cancel).</summary>
    Friend Shared Async Function StartAsync(broadcastId As String, receiverDeviceId As String, receiverName As String,
                                            Optional ct As CancellationToken = Nothing) As Task(Of LiveCastResult)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent Is Nothing Then Return New LiveCastResult With {.Ok = False, .Sentence = Localization.T("Не удалось воспроизвести.")}
        Return Await StartCoreAsync(
            Function(bId, rId, token) agent.CastAsync(bId, rId, token),
            LiveSessionState.Current,
            Sub() LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged),
            broadcastId,
            receiverDeviceId,
            receiverName,
            CastAnswerTimeout,
            ct)
    End Function

    ''' <summary>Testable core of <see cref="StartAsync"/> with injected cast delegate, state and timeout.</summary>
    Friend Shared Async Function StartCoreAsync(castCall As Func(Of String, String, CancellationToken, Task(Of Tuple(Of Boolean, String))),
                                                state As LiveSessionState,
                                                onChanged As Action,
                                                broadcastId As String,
                                                receiverDeviceId As String,
                                                receiverName As String,
                                                timeout As TimeSpan,
                                                ct As CancellationToken) As Task(Of LiveCastResult)
        If castCall Is Nothing OrElse state Is Nothing Then
            Return New LiveCastResult With {.Ok = False, .Sentence = Localization.T("Не удалось воспроизвести.")}
        End If
        Try
            Using cts As CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct)
                cts.CancelAfter(timeout)
                Dim result As Tuple(Of Boolean, String) = Await castCall(broadcastId, receiverDeviceId, cts.Token)
                If result IsNot Nothing AndAlso result.Item1 Then
                    state.CastBroadcastId = If(broadcastId, "")
                    state.CastReceiverId = If(receiverDeviceId, "")
                    state.CastReceiverName = If(receiverName, "")
                    onChanged?.Invoke()
                    Return New LiveCastResult With {.Ok = True, .Sentence = Localization.TF("Воспроизводится на: {0}", receiverName)}
                End If
                If ct.IsCancellationRequested Then
                    Return New LiveCastResult With {.Ok = False, .Sentence = ""}
                End If
                Return New LiveCastResult With {.Ok = False, .Sentence = RefusalSentence(If(result Is Nothing, "", result.Item2))}
            End Using
        Catch
            If ct.IsCancellationRequested Then
                Return New LiveCastResult With {.Ok = False, .Sentence = ""}
            End If
            Return New LiveCastResult With {.Ok = False, .Sentence = Localization.T("Не удалось воспроизвести.")}
        End Try
    End Function

    ''' <summary>The person stops the playback on the receiver: the receiver is forgotten first, then the receiver is told.</summary>
    Friend Shared Async Function StopAsync() As Task
        Dim state As LiveSessionState = LiveSessionState.Current
        Dim receiverId As String = state.CastReceiverId
        Dim broadcastId As String = If(String.IsNullOrEmpty(state.CastBroadcastId), LiveBroadcastHost.Controller().State.BroadcastId, state.CastBroadcastId)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        state.CastBroadcastId = ""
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
        If Not String.IsNullOrEmpty(state.CastBroadcastId) AndAlso Not String.Equals(state.CastBroadcastId, broadcastId, StringComparison.Ordinal) Then Return
        Dim receiverId As String = state.CastReceiverId
        Dim targetBroadcastId As String = If(String.IsNullOrEmpty(state.CastBroadcastId), broadcastId, state.CastBroadcastId)
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        If agent IsNot Nothing AndAlso Not String.IsNullOrEmpty(targetBroadcastId) Then
            Try
                Task.Run(Function() agent.CastStopAsync(targetBroadcastId, receiverId, CancellationToken.None))
            Catch
            End Try
        End If
        state.CastBroadcastId = ""
        state.CastReceiverId = ""
        state.CastReceiverName = ""
        LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
    End Sub

    ''' <summary>Clears active cast state when the receiver or server reports <c>cast-stop</c>.</summary>
    Friend Shared Function ClearIfStopped(broadcastId As String, receiverDeviceId As String,
                                          Optional state As LiveSessionState = Nothing,
                                          Optional onChanged As Action = Nothing) As Boolean
        Dim targetState As LiveSessionState = If(state, LiveSessionState.Current)
        If String.IsNullOrEmpty(targetState.CastReceiverId) Then Return False
        If Not String.IsNullOrEmpty(targetState.CastBroadcastId) AndAlso Not String.IsNullOrEmpty(broadcastId) AndAlso
           Not String.Equals(targetState.CastBroadcastId, broadcastId, StringComparison.Ordinal) Then
            Return False
        End If
        If Not String.IsNullOrEmpty(receiverDeviceId) AndAlso
           Not String.Equals(targetState.CastReceiverId, receiverDeviceId, StringComparison.Ordinal) Then
            Return False
        End If
        targetState.CastBroadcastId = ""
        targetState.CastReceiverId = ""
        targetState.CastReceiverName = ""
        If onChanged IsNot Nothing Then
            onChanged.Invoke()
        Else
            LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
        End If
        Return True
    End Function

    ''' <summary>Clears active third-party cast state if the broadcast disappeared from a live directory snapshot.</summary>
    Friend Shared Function ReconcileWithDirectory(snapshot As ExchangeDirectorySnapshot, ownBroadcastId As String,
                                                  Optional state As LiveSessionState = Nothing,
                                                  Optional onChanged As Action = Nothing) As Boolean
        Dim targetState As LiveSessionState = If(state, LiveSessionState.Current)
        If String.IsNullOrEmpty(targetState.CastReceiverId) OrElse String.IsNullOrEmpty(targetState.CastBroadcastId) Then Return False
        If snapshot Is Nothing OrElse snapshot.Revision <= 0 Then Return False
        If Not String.IsNullOrEmpty(ownBroadcastId) AndAlso String.Equals(targetState.CastBroadcastId, ownBroadcastId, StringComparison.Ordinal) Then
            Return False
        End If
        If snapshot.Broadcasts IsNot Nothing AndAlso
           snapshot.Broadcasts.Any(Function(b) b IsNot Nothing AndAlso String.Equals(b.BroadcastId, targetState.CastBroadcastId, StringComparison.Ordinal)) Then
            Return False
        End If
        targetState.CastBroadcastId = ""
        targetState.CastReceiverId = ""
        targetState.CastReceiverName = ""
        If onChanged IsNot Nothing Then
            onChanged.Invoke()
        Else
            LiveBroadcastSession.Current.Raise(LiveSessionChange.CastChanged)
        End If
        Return True
    End Function

End Class
