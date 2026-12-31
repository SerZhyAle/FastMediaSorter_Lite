Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO

''' <summary>What changed in the live session (FMSWIN-0393 stage 16-A1b).</summary>
Friend Enum LiveSessionChange
    Started = 0
    Stopped = 1
    SourceEnded = 2
    Refused = 3
    CastChanged = 4
    NoteChanged = 5
End Enum

''' <summary>The one question of the relay consent: asked only when <see cref="LiveBroadcastSession.RelayConsentNeed"/> returns one.
''' The window shows its statement and calls <see cref="Remember"/> on Yes.</summary>
Friend NotInheritable Class RelayConsentNeed

    Private ReadOnly _write As Action(Of String, String)

    Friend Sub New(server As String, pin As String, write As Action(Of String, String))
        Me.Server = server
        Me.Pin = pin
        _write = write
    End Sub

    Friend ReadOnly Property Server As String
    Friend ReadOnly Property Pin As String

    ''' <summary>Records the consent for this server identity (never for a link or a content key).</summary>
    Friend Sub Remember()
        ExchangeRelayConsent.Remember(Server, Pin, _write)
    End Sub

End Class

''' <summary>Every act on the live broadcast as one method (FMSWIN-0393 stage 16-A1b, structure/sm-broadcasts.md 10.3, M-4, M-5, M-11,
''' M-12, M-14, M-15). The only class that writes to <c>LiveBroadcastHost.Controller()</c>. It reads and writes
''' <see cref="LiveSessionState.Current"/>, touches no thread and raises <see cref="Changed"/> on the caller's thread. A method that
''' fails returns the sentence the person reads; "" is success.</summary>
Friend NotInheritable Class LiveBroadcastSession

    Private Shared ReadOnly _current As New LiveBroadcastSession()

    Friend Shared ReadOnly Property Current As LiveBroadcastSession
        Get
            Return _current
        End Get
    End Property

    Private Sub New()
    End Sub

    Friend Event Changed As Action(Of LiveSessionChange)

    Friend Sub Raise(change As LiveSessionChange)
        RaiseEvent Changed(change)
    End Sub

    ' --- the relay consent ---

    ''' <summary>Nothing when no question is due: a link password is set, there is no exchange agent, the agent cannot seal, or the
    ''' consent for this server is already given. Otherwise the server and the pin the consent is for.</summary>
    Friend Function RelayConsentNeed() As RelayConsentNeed
        Dim agent As ExchangeDeviceAgent = ExchangeDeviceHost.Current
        Return Decide(LiveSessionState.Current.EffectiveLinkPassword, agent IsNot Nothing,
            Function() agent.CanSealBroadcast(),
            Function()
                Dim status As ExchangeDeviceStatus = agent.GetStatus()
                Return Tuple.Create(status.PublicEndpoint, status.Fingerprint)
            End Function,
            Function(key) GetSetting(App_name, Second_App_Name, key, ""),
            Sub(key, value) SaveSetting(App_name, Second_App_Name, key, value))
    End Function

    ''' <summary>The decision of <see cref="RelayConsentNeed"/> over its inputs (the seam for facts).</summary>
    Friend Shared Function Decide(linkPassword As String, hasAgent As Boolean, canSeal As Func(Of Boolean),
                                  identity As Func(Of Tuple(Of String, String)),
                                  read As Func(Of String, String), write As Action(Of String, String)) As RelayConsentNeed
        If Not String.IsNullOrEmpty(linkPassword) Then Return Nothing
        If Not hasAgent Then Return Nothing
        If Not canSeal.Invoke() Then Return Nothing
        Dim who As Tuple(Of String, String) = identity.Invoke()
        If ExchangeRelayConsent.IsGiven(who.Item1, who.Item2, read) Then Return Nothing
        Return New RelayConsentNeed(who.Item1, who.Item2, write)
    End Function

    ' --- start and stop ---

    ''' <summary>Saves the stored values, builds the request from the state and starts. A refusal is in <c>LastRefusal</c> too.</summary>
    Friend Function Start() As LiveStartResult
        Dim state As LiveSessionState = LiveSessionState.Current
        state.LastRefusal = ""
        If Not state.SourceChosen Then
            state.LastRefusal = Localization.T("Выберите источник для начала трансляции.")
            RaiseEvent Changed(LiveSessionChange.Refused)
            Return LiveStartResult.Failed(LiveStartRefusal.SourceUnavailable)
        End If
        state.SaveStored()
        Dim request As LiveStartRequest = LiveStartRequestBuilder.Build(state)
        ' The controller reads "" as "no password", so an emptied field is refused here unless that was chosen (Z.1).
        Dim result As LiveStartResult = If(Not state.NoPassword AndAlso request.Password.Length = 0,
                                           LiveStartResult.Failed(LiveStartRefusal.InvalidLinkPassword),
                                           LiveBroadcastHost.Controller().Start(request))
        If Not result.Ok Then
            Dim isVideo As Boolean = state.Kind = LiveSessionKind.Screen OrElse state.Kind = LiveSessionKind.Camera
            state.LastRefusal = LiveStartRefusals.Sentence(result, state.AudioPort, isVideo, state.AllowLanVideoViewers)
            RaiseEvent Changed(LiveSessionChange.Refused)
            Return result
        End If
        Dim previousOwnId As String = state.OnAirBroadcastId
        state.OnAirBroadcastId = LiveBroadcastHost.Controller().State.BroadcastId
        If String.IsNullOrEmpty(state.CastBroadcastId) OrElse String.Equals(state.CastBroadcastId, previousOwnId, StringComparison.Ordinal) Then
            state.CastBroadcastId = ""
            state.CastReceiverId = ""
            state.CastReceiverName = ""
        End If
        state.ExchangeNote = ""
        RaiseEvent Changed(LiveSessionChange.Started)
        Return result
    End Function

    ''' <summary>Stops the broadcast and a cast that plays it. Returns at once when nothing was on air.</summary>
    Friend Sub [Stop]()
        Dim state As LiveSessionState = LiveSessionState.Current
        Dim controller As LiveBroadcastController = LiveBroadcastHost.Controller()
        If String.IsNullOrEmpty(state.OnAirBroadcastId) AndAlso Not controller.State.Running Then Return
        LiveCastFlow.StopIfAny(controller.State.BroadcastId)
        controller.Stop()
        state.OnAirBroadcastId = ""
        state.ExchangeNote = ""
        state.IdleCause = LiveIdleCause.Stopped
        RaiseEvent Changed(LiveSessionChange.Stopped)
    End Sub

    ''' <summary>The source went away and the controller has already ended the broadcast: what is left is the state and the sentence.</summary>
    Friend Sub SourceEnded(reason As String)
        Dim state As LiveSessionState = LiveSessionState.Current
        LiveCastFlow.StopIfAny(state.OnAirBroadcastId)
        Dim wasWindow As Boolean = Not String.IsNullOrEmpty(state.WindowTitle) OrElse Not String.IsNullOrEmpty(state.WindowProcess)
        state.OnAirBroadcastId = ""
        state.ExchangeNote = ""
        state.IdleCause = LiveIdleCause.SourceEnded
        state.LastRefusal = LiveStartRefusals.SourceEndedSentence(reason, state.Kind, wasWindow)
        RaiseEvent Changed(LiveSessionChange.SourceEnded)
    End Sub

    ' --- the hand-out ---

    ''' <summary>The channels hand out what the controller built and nothing else.</summary>
    Private Shared Function HandOffReady(state As LiveProducerState) As Boolean
        Return LiveStartRefusals.HandOffRefusal(state).Length = 0
    End Function

    Friend Function CopyLink() As String
        Dim state As LiveProducerState = LiveBroadcastHost.Controller().State
        If Not HandOffReady(state) Then Return LiveStartRefusals.HandOffRefusal(state)
        ' The link carries the barcode text: the descriptor with its `auth` member, never the password.
        Dim url As String = LiveProducerDescriptorWriter.LinkText(state.BarcodeText)
        Return If(SecureClipboard.SetSecret(url), "", Localization.T("Не удалось скопировать."))
    End Function

    Friend Function CopyCode() As String
        Dim state As LiveProducerState = LiveBroadcastHost.Controller().State
        If Not HandOffReady(state) Then Return LiveStartRefusals.HandOffRefusal(state)
        Dim text As String = state.BarcodeText
        Return If(SecureClipboard.SetSecret(text), "", Localization.T("Не удалось скопировать."))
    End Function

    Friend Function CopyPassword() As String
        Return If(SecureClipboard.SetSecret(LiveSessionState.Current.EffectiveLinkPassword), "", Localization.T("Не удалось скопировать."))
    End Function

    ''' <summary>A new link password of eight characters (the page's "Random").</summary>
    Friend Shared Function NewPassword() As String
        Return LiveProducerTokens.NewId().Substring(0, 8)
    End Function

    ''' <summary>Withdraws the link on air: the link pair gets a new password, kept in <c>LinkPassword</c>. The window has always made
    ''' this one from a whole broadcast id, and keeps doing so.</summary>
    Friend Function RotateLinkPassword() As Boolean
        Dim fresh As String = LiveProducerTokens.NewId()
        If Not LiveBroadcastHost.Controller().RotateLinkPassword(fresh) Then Return False
        LiveSessionState.Current.LinkPassword = fresh
        Return True
    End Function

    Friend Function NextFileName() As String
        Dim state As LiveSessionState = LiveSessionState.Current
        state.FileNumber += 1
        Return LiveProducerDescriptorWriter.FileName(state.FileNumber)
    End Function

    ''' <summary>"" on success, else the sentence.</summary>
    Friend Function WriteFile(path As String) As String
        Dim state As LiveProducerState = LiveBroadcastHost.Controller().State
        If Not HandOffReady(state) Then Return LiveStartRefusals.HandOffRefusal(state)
        Try
            File.WriteAllBytes(path, LiveProducerDescriptorWriter.FileContent(state.DescriptorJson))
            Return ""
        Catch
            Return Localization.T("Не удалось записать файл.")
        End Try
    End Function

    ''' <summary>The QR picture of the barcode text; Nothing when there is no hand-out.</summary>
    Friend Function QrImage() As Byte()
        Dim state As LiveProducerState = LiveBroadcastHost.Controller().State
        If Not HandOffReady(state) Then Return Nothing
        Return QrPng.Render(state.BarcodeText)
    End Function

End Class
