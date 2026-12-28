#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' REMOTE-CONTROL 0.6 rules 8, 9, 10 and 12: the judge of the target.
'
' ONE pure function decides what happens to an opened request when ITS TURN comes (rule 9: a request is judged against the
' grants as they stand then, after any ask has been accepted). It reads a settings snapshot, the opened request, the
' controller, the clock, the verb catalogue and a read-only view of the ring, and changes nothing. Order, first match wins:
'
'   1. the switch is off                                     -> Refuse not-permitted      (rule 8; nothing is recorded)
'   2. the controller is not ticked, or its key differs      -> Refuse not-permitted      (rule 9; nothing is recorded)
'   3. the payload did not pass the shape checks             -> Refuse bad-argument / too-large / schema   (rule 5)
'   4. the verb is not a remote verb of the catalogue        -> Refuse unknown-verb       (rule 13)
'   5. the verb's risk class is not granted to the controller-> Refuse not-permitted      (rule 9)
'   6. an args member the verb does not have                 -> Refuse bad-argument       (rule 5, R5)
'   7. issuedAt + ttl + 300 s is past, or issuedAt > now+300 -> Refuse expired            (rule 12, R7)
'   8. the ring holds the request id of this controller      -> Replay the stored answer  (rule 12, R6; busy while Running)
'   9. consent: confirm device, or the class is on ask       -> NeedConsent (60 s); otherwise Run   (rule 10, R2, R3)
'
' After the person accepted a NeedConsent the binding judges again with consentGiven True, against the settings then in
' force: a controller removed meanwhile is step 2 and the answer is not-permitted (R10b). A refusal at steps 4 to 6 is
' recorded in the ring by the binding (RecordInRing) so a repeated box is answered with the same refusal, never re-judged
' against grants that have widened since; steps 1 and 2 are not recorded (rule 8: nothing else happens), nor is step 3
' (no usable request id or verb to key it) or step 7 (the request never ran and a controller clock that was ahead may
' catch up). A Replay is reached only when steps 1 to 7 still pass, so a revoked controller never reads a stored answer.

''' <summary>The controller as the binding found it in the box it opened (rule 4): the device id and the key the target
''' trusts for it. Never the clear fromDeviceId of the frame.</summary>
Public NotInheritable Class RemoteControlControllerRef

    Public ReadOnly Property DeviceId As String
    Public ReadOnly Property KeyId As String

    ''' <summary>The controller's name from the target's own list (the grant or the directory), when the binding knows
    ''' it: the asker of the power title of rule 22 (FMSWIN-0625). Never anything the controller wrote.</summary>
    Public ReadOnly Property DeviceName As String

    ''' <summary>True when the host verified this sender as a DEVICE-EXCHANGE 1.43 circle member (item IT).</summary>
    Public ReadOnly Property IsVerifiedCircleMember As Boolean

    Public Sub New(deviceId As String, keyId As String, Optional deviceName As String = Nothing, Optional isVerifiedCircleMember As Boolean = False)
        Me.DeviceId = If(deviceId, String.Empty)
        Me.KeyId = If(keyId, String.Empty)
        Me.DeviceName = If(deviceName, String.Empty)
        Me.IsVerifiedCircleMember = isVerifiedCircleMember
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlControllerRef)
    End Function

End Class

''' <summary>One request as it reaches the judge: the account entry it arrived on, the controller, the request id of the frame
''' (and of the box context) and what the parser made of the clear payload.</summary>
Public NotInheritable Class RemoteControlInbound

    Public ReadOnly Property EntryId As String
    Public ReadOnly Property Controller As RemoteControlControllerRef
    Public ReadOnly Property RequestId As String
    Public ReadOnly Property Parsed As RemoteControlParseOutcome

    Public Sub New(entryId As String, controller As RemoteControlControllerRef, requestId As String, parsed As RemoteControlParseOutcome)
        If controller Is Nothing Then Throw New ArgumentNullException(NameOf(controller))
        If parsed Is Nothing Then Throw New ArgumentNullException(NameOf(parsed))
        Me.EntryId = If(entryId, String.Empty)
        Me.Controller = controller
        Me.RequestId = If(requestId, String.Empty)
        Me.Parsed = parsed
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlInbound)
    End Function

End Class

Public Enum RemoteControlDecisionKind
    ''' <summary>Begin the ring entry, then run the verb.</summary>
    Run = 0
    ''' <summary>Ask the person on this device; run only if accepted within 60 seconds, else answer declined.</summary>
    NeedConsent = 1
    ''' <summary>Answer with <see cref="RemoteControlDecision.Refusal"/>; nothing runs.</summary>
    Refuse = 2
    ''' <summary>Answer with <see cref="RemoteControlDecision.StoredAnswer"/>; nothing runs again.</summary>
    Replay = 3
End Enum

Public NotInheritable Class RemoteControlDecision

    Public ReadOnly Property Kind As RemoteControlDecisionKind

    ''' <summary>For Refuse.</summary>
    Public ReadOnly Property Refusal As RemoteControlRefusal

    ''' <summary>For Replay: the stored answer (the busy answer while the ring entry is still Running).</summary>
    Public ReadOnly Property StoredAnswer As RemoteControlAnswer

    ''' <summary>For Run and NeedConsent: the verb of the catalogue and the controller's grant.</summary>
    Public ReadOnly Property Verb As RemoteControlVerbInfo
    Public ReadOnly Property Grant As RemoteControlGrant

    ''' <summary>The parsed request, when the payload passed the shape checks.</summary>
    Public ReadOnly Property Request As RemoteControlRequest

    ''' <summary>For Refuse: whether the binding enters the answer in the ring (see the header of this file).</summary>
    Public ReadOnly Property RecordInRing As Boolean

    Private Sub New(kind As RemoteControlDecisionKind, refusal As RemoteControlRefusal, storedAnswer As RemoteControlAnswer, verb As RemoteControlVerbInfo, grant As RemoteControlGrant, request As RemoteControlRequest, recordInRing As Boolean)
        Me.Kind = kind
        Me.Refusal = refusal
        Me.StoredAnswer = storedAnswer
        Me.Verb = verb
        Me.Grant = grant
        Me.Request = request
        Me.RecordInRing = recordInRing
    End Sub

    Friend Shared Function RunIt(verb As RemoteControlVerbInfo, grant As RemoteControlGrant, request As RemoteControlRequest) As RemoteControlDecision
        Return New RemoteControlDecision(RemoteControlDecisionKind.Run, Nothing, Nothing, verb, grant, request, False)
    End Function

    Friend Shared Function Ask(verb As RemoteControlVerbInfo, grant As RemoteControlGrant, request As RemoteControlRequest) As RemoteControlDecision
        Return New RemoteControlDecision(RemoteControlDecisionKind.NeedConsent, Nothing, Nothing, verb, grant, request, False)
    End Function

    Friend Shared Function Refused(refusal As RemoteControlRefusal, recordInRing As Boolean, request As RemoteControlRequest) As RemoteControlDecision
        Return New RemoteControlDecision(RemoteControlDecisionKind.Refuse, refusal, Nothing, Nothing, Nothing, request, recordInRing)
    End Function

    Friend Shared Function Replayed(answer As RemoteControlAnswer, request As RemoteControlRequest) As RemoteControlDecision
        Return New RemoteControlDecision(RemoteControlDecisionKind.Replay, Nothing, answer, Nothing, Nothing, request, False)
    End Function

    ''' <summary>The answer to send for a Refuse or a Replay; Nothing for Run and NeedConsent.</summary>
    Public Function AnswerToSend() As RemoteControlAnswer
        Select Case Kind
            Case RemoteControlDecisionKind.Refuse : Return RemoteControlAnswer.FromRefusal(Refusal)
            Case RemoteControlDecisionKind.Replay : Return StoredAnswer
            Case Else : Return Nothing
        End Select
    End Function

    Public Overrides Function ToString() As String
        Select Case Kind
            Case RemoteControlDecisionKind.Refuse : Return "Refuse:" & Refusal.Token
            Case Else : Return Kind.ToString()
        End Select
    End Function

End Class

Public Module RemoteControlJudge

    ''' <summary>Judges one request at its turn. Pure: it reads the arguments and returns a value.</summary>
    ''' <param name="settings">The switch and the grants as they stand now.</param>
    ''' <param name="inbound">The request, its controller and its id.</param>
    ''' <param name="now">The target's own clock.</param>
    ''' <param name="catalogue">The remote verbs of the program's manifest (rule 6 and 7).</param>
    ''' <param name="ring">The handled requests; Nothing reads as an empty ring.</param>
    ''' <param name="consentGiven">True when the person accepted this request's ask and its turn has come again.</param>
    Public Function Judge(settings As RemoteControlSettings,
                          inbound As RemoteControlInbound,
                          now As DateTimeOffset,
                          catalogue As IRemoteControlVerbCatalogue,
                          ring As IRemoteControlRingReader,
                          consentGiven As Boolean) As RemoteControlDecision
        If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
        If inbound Is Nothing Then Throw New ArgumentNullException(NameOf(inbound))

        Dim request As RemoteControlRequest = inbound.Parsed.Request
        Dim isPersonalMember As Boolean = settings.AccessMode = RemoteControlAccessMode.Personal AndAlso
                                            inbound.Controller.IsVerifiedCircleMember AndAlso
                                            Not String.IsNullOrEmpty(inbound.Controller.KeyId)

        Dim grant As RemoteControlGrant = Nothing
        If isPersonalMember Then
            grant = RemoteControlGrant.PersonalMember(inbound.Controller.DeviceId, inbound.Controller.KeyId, inbound.Controller.DeviceName)
        Else
            If Not settings.ListeningOn Then Return RemoteControlDecision.Refused(RemoteControlRefusal.NotPermitted, False, request)

            grant = settings.Controller(inbound.EntryId, inbound.Controller.DeviceId)
            If grant Is Nothing OrElse String.IsNullOrEmpty(inbound.Controller.KeyId) OrElse Not String.Equals(grant.KeyId, inbound.Controller.KeyId, StringComparison.Ordinal) Then
                Return RemoteControlDecision.Refused(RemoteControlRefusal.NotPermitted, False, request)
            End If
        End If

        If Not inbound.Parsed.IsOk Then Return RemoteControlDecision.Refused(inbound.Parsed.Refusal, False, Nothing)

        Dim verb As RemoteControlVerbInfo = If(catalogue Is Nothing, Nothing, catalogue.TryGet(request.Verb))
        If verb Is Nothing Then Return RemoteControlDecision.Refused(RemoteControlRefusal.UnknownVerb, True, request)

        Dim level As RemoteControlGrantLevel
        If isPersonalMember Then
            level = RemoteControlGrantLevel.Always
        Else
            Dim catVerbs As IEnumerable(Of RemoteControlVerbInfo) = CatalogueVerbs(catalogue)
            level = grant.LevelFor(verb, catVerbs)
            If level = RemoteControlGrantLevel.NoAccess Then Return RemoteControlDecision.Refused(RemoteControlRefusal.NotPermitted, True, request)
        End If

        For Each arg As RemoteControlArg In request.Args
            If Not verb.AllowsArg(arg.Name) Then Return RemoteControlDecision.Refused(RemoteControlRefusal.BadArgument, True, request)
        Next

        If RemoteControlTime.IsExpired(request.IssuedAt, request.TtlSeconds, now) Then Return RemoteControlDecision.Refused(RemoteControlRefusal.Expired, False, request)

        If ring IsNot Nothing Then
            Dim entry As RemoteControlRingEntry = ring.TryGet(inbound.Controller.DeviceId, inbound.RequestId, now)
            If entry IsNot Nothing Then
                If entry.State = RemoteControlRingState.Completed AndAlso entry.Answer IsNot Nothing Then Return RemoteControlDecision.Replayed(entry.Answer, request)
                Return RemoteControlDecision.Replayed(RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy), request)
            End If
        End If

        If isPersonalMember OrElse consentGiven Then Return RemoteControlDecision.RunIt(verb, grant, request)
        If verb.Confirm = RemoteControlConfirm.Device OrElse level = RemoteControlGrantLevel.Ask Then Return RemoteControlDecision.Ask(verb, grant, request)
        Return RemoteControlDecision.RunIt(verb, grant, request)
    End Function

    ''' <summary>Rules 8 and 9 once more for a request that has already been let through and then waited (the countdown of rule
    ''' 22): the switch is still on, the controller is still ticked under the same key and still holds the class. Nothing else is
    ''' judged - the time window and the consent belong to the turn the request had.</summary>
    Public Function StillPermitted(settings As RemoteControlSettings, inbound As RemoteControlInbound, risk As RemoteControlRisk) As Boolean
        If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
        If inbound Is Nothing Then Throw New ArgumentNullException(NameOf(inbound))
        If settings.AccessMode = RemoteControlAccessMode.Personal AndAlso
           inbound.Controller.IsVerifiedCircleMember AndAlso
           Not String.IsNullOrEmpty(inbound.Controller.KeyId) Then
            Return True
        End If
        If Not settings.ListeningOn Then Return False
        Dim grant As RemoteControlGrant = settings.Controller(inbound.EntryId, inbound.Controller.DeviceId)
        Return grant IsNot Nothing AndAlso Not String.IsNullOrEmpty(inbound.Controller.KeyId) AndAlso
               String.Equals(grant.KeyId, inbound.Controller.KeyId, StringComparison.Ordinal) AndAlso grant.IsGranted(risk)
    End Function

    ''' <summary>Rule 9 (0.19): per-command version of <see cref="StillPermitted"/> for a waiting power command.</summary>
    Public Function StillPermitted(settings As RemoteControlSettings, inbound As RemoteControlInbound,
                                   verb As RemoteControlVerbInfo, Optional catalogue As IRemoteControlVerbCatalogue = Nothing) As Boolean
        If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
        If inbound Is Nothing Then Throw New ArgumentNullException(NameOf(inbound))
        If verb Is Nothing Then Return False
        If settings.AccessMode = RemoteControlAccessMode.Personal AndAlso
           inbound.Controller.IsVerifiedCircleMember AndAlso
           Not String.IsNullOrEmpty(inbound.Controller.KeyId) Then
            Return True
        End If
        If Not settings.ListeningOn Then Return False
        Dim grant As RemoteControlGrant = settings.Controller(inbound.EntryId, inbound.Controller.DeviceId)
        Return grant IsNot Nothing AndAlso Not String.IsNullOrEmpty(inbound.Controller.KeyId) AndAlso
               String.Equals(grant.KeyId, inbound.Controller.KeyId, StringComparison.Ordinal) AndAlso
               grant.LevelFor(verb, CatalogueVerbs(catalogue)) <> RemoteControlGrantLevel.NoAccess
    End Function

    Private Function CatalogueVerbs(catalogue As IRemoteControlVerbCatalogue) As IEnumerable(Of RemoteControlVerbInfo)
        Dim concrete As RemoteControlVerbCatalogue = TryCast(catalogue, RemoteControlVerbCatalogue)
        If concrete IsNot Nothing Then Return concrete.Verbs()
        Return Nothing
    End Function

End Module
#End If
