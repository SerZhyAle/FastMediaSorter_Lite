#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Xunit

''' <summary>FMSWIN-0373 P3: the judge of REMOTE-CONTROL 0.6 (rules 8 to 10 and 12) as pure judgements - cases R2, R3, R5, R7
''' and R10b of the contract's section 4, with nothing running, nothing sealed and no clock but the argument.</summary>
Public Class RemoteControlJudgeTests

    Private Shared Sub AssertRefused(decision As RemoteControlDecision, refusal As RemoteControlRefusal)
        Assert.Equal(RemoteControlDecisionKind.Refuse, decision.Kind)
        Assert.Same(refusal, decision.Refusal)
    End Sub

    <Fact>
    Public Sub Switch_IsOffByDefault_AndEveryRequestIsNotPermitted()
        Assert.False(RemoteControlSettings.Off.ListeningOn)
        Dim off As RemoteControlSettings = RemoteControlSettings.Off.TickController(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, "Phone")
        AssertRefused(RemoteControlTestKit.Judge(off, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status"))), RemoteControlRefusal.NotPermitted)
        ' the switch outranks everything, also a payload that would be malformed
        AssertRefused(RemoteControlTestKit.Judge(off, RemoteControlTestKit.Inbound("not json")), RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub R2_ControllerNotTicked_IsNotPermitted()
        Dim nobody As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(nobody, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status")))
        AssertRefused(decision, RemoteControlRefusal.NotPermitted)
        Assert.False(decision.RecordInRing)
    End Sub

    <Fact>
    Public Sub R2_TickedWithDefaults_StatusRunsWithNobodyConfirming()
        Dim grant As RemoteControlGrant = RemoteControlTestKit.Ticked().Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId)
        Assert.True(grant.IsGranted(RemoteControlRisk.Safe))
        Assert.Equal(RemoteControlConsent.Always, grant.ConsentFor(RemoteControlRisk.Safe))
        Assert.False(grant.IsGranted(RemoteControlRisk.ReadsUserData))
        Assert.False(grant.IsGranted(RemoteControlRisk.WritesUserData))
        Assert.False(grant.IsGranted(RemoteControlRisk.LeavesMachine))
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(RemoteControlTestKit.Ticked(), RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status")))
        Assert.Equal(RemoteControlDecisionKind.Run, decision.Kind)
        Assert.Equal("status", decision.Verb.Name)
    End Sub

    <Fact>
    Public Sub R2_ReadsUserDataVerb_IsNotPermittedUntilTheClassIsGranted_ThenAsks()
        Dim read As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance read"))
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim refused As RemoteControlDecision = RemoteControlTestKit.Judge(settings, read)
        AssertRefused(refused, RemoteControlRefusal.NotPermitted)
        Assert.True(refused.RecordInRing)

        Dim granted As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.ReadsUserData, RemoteControlRisks.DefaultConsent(RemoteControlRisk.ReadsUserData)))
        Dim asks As RemoteControlDecision = RemoteControlTestKit.Judge(granted, read)
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, asks.Kind)
        Assert.Equal("conformance read", asks.Verb.Name)
    End Sub

    <Fact>
    Public Sub R2_ReadsUserDataClassOnAlways_RunsUnconfirmed()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim always As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Always))
        Assert.Equal(RemoteControlDecisionKind.Run, RemoteControlTestKit.Judge(always, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance read"))).Kind)
    End Sub

    <Fact>
    Public Sub SafeClass_CanBeSetToAsk_AndThenAsks()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim ask As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.Safe, RemoteControlConsent.Ask))
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, RemoteControlTestKit.Judge(ask, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status"))).Kind)
    End Sub

    <Fact>
    Public Sub R3_ConfirmDevice_AsksUnderAClassGrantedAlways_AndRunsOnlyAfterAcceptance()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Assert.Equal(RemoteControlConsent.Always, settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).ConsentFor(RemoteControlRisk.Safe))
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance confirm"))
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(settings, inbound)
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, decision.Kind)
        Assert.Equal(RemoteControlConfirm.Device, decision.Verb.Confirm)
        Assert.Equal(RemoteControlDecisionKind.Run, RemoteControlTestKit.Judge(settings, inbound, consentGiven:=True).Kind)
    End Sub

    <Fact>
    Public Sub R3_NoAnswerIn60Seconds_IsDeclined_RefusedWithExit16()
        Dim shown As DateTimeOffset = RemoteControlTestKit.Now0
        Assert.True(RemoteControlTime.ConsentWindowOpen(shown, shown.AddSeconds(59)))
        Assert.True(RemoteControlTime.ConsentWindowOpen(shown, shown.AddSeconds(60)))
        Assert.False(RemoteControlTime.ConsentWindowOpen(shown, shown.AddSeconds(61)))
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Declined)
        Assert.Equal(RemoteControlStatus.Refused, answer.Status)
        Assert.Equal(16, answer.ExitCode)
        Assert.Equal("declined", answer.Reason)
        Assert.Equal(60, RemoteControlLimits.ConsentWindowSeconds)
    End Sub

    <Fact>
    Public Sub R5_UnknownArgsMember_IsBadArgument_AndNothingRuns()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim unknown As RemoteControlDecision = RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("go", "{""target"":""a"",""force"":true}")))
        AssertRefused(unknown, RemoteControlRefusal.BadArgument)
        Assert.Equal(10, RemoteControlAnswer.FromRefusal(unknown.Refusal).ExitCode)
        ' a verb with no options refuses any member
        AssertRefused(RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status", "{""x"":1}"))), RemoteControlRefusal.BadArgument)
        ' the verb's own options pass
        Assert.Equal(RemoteControlDecisionKind.Run, RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("go", "{""target"":""a"",""mode"":""b""}"))).Kind)
    End Sub

    <Fact>
    Public Sub R5_ANotGrantedClassIsNotPermitted_BeforeTheArgumentsAreJudged()
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(RemoteControlTestKit.Ticked(), RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance read", "{""unknown"":1}")))
        AssertRefused(decision, RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub UnknownVerb_AndAVerbThatIsNotRemote_AreBothUnknownVerb()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        AssertRefused(RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("format-disk"))), RemoteControlRefusal.UnknownVerb)
        Assert.Equal(10, RemoteControlRefusal.UnknownVerb.ExitCode)
    End Sub

    <Fact>
    Public Sub ControllerWithAnotherKey_IsNotPermitted()
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(RemoteControlTestKit.Ticked(), RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status"), keyId:="key-changed"))
        AssertRefused(decision, RemoteControlRefusal.NotPermitted)
        AssertRefused(RemoteControlTestKit.Judge(RemoteControlTestKit.Ticked(), RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status"), keyId:="")), RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub MalformedPayload_OfATickedController_CarriesTheParserRefusal()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        AssertRefused(RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound("{""v"":2,""verb"":""status""}")), RemoteControlRefusal.Schema)
        AssertRefused(RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound("[]")), RemoteControlRefusal.BadArgument)
    End Sub

    <Fact>
    Public Sub R7_ARequestOlderThanItsWindow_IsExpired()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim old As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status", issuedAt:=RemoteControlTestKit.Now0.AddSeconds(-1000)))
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(settings, old)
        AssertRefused(decision, RemoteControlRefusal.Expired)
        Assert.Equal(RemoteControlStatus.Refused, RemoteControlAnswer.FromRefusal(decision.Refusal).Status)
        Assert.Equal(2, RemoteControlAnswer.FromRefusal(decision.Refusal).ExitCode)
    End Sub

    <Theory>
    <InlineData(-420, False)>
    <InlineData(-421, True)>
    <InlineData(-300, False)>
    <InlineData(0, False)>
    <InlineData(300, False)>
    <InlineData(301, True)>
    Public Sub R7_TheWindowIsTtlPlus300Seconds_AndNoMoreThan300SecondsAhead(offsetSeconds As Integer, expired As Boolean)
        Dim issuedAt As DateTimeOffset = RemoteControlTestKit.Now0.AddSeconds(offsetSeconds)
        Assert.Equal(expired, RemoteControlTime.IsExpired(issuedAt, 120, RemoteControlTestKit.Now0))
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(RemoteControlTestKit.Ticked(), RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status", issuedAt:=issuedAt, ttl:=120)))
        Assert.Equal(If(expired, RemoteControlDecisionKind.Refuse, RemoteControlDecisionKind.Run), decision.Kind)
    End Sub

    <Fact>
    Public Sub R7_ARequestThatWaitedBehindAnAsk_IsJudgedWhenItsTurnComes()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance confirm", ttl:=10))
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, RemoteControlTestKit.Judge(settings, inbound).Kind)
        ' the person accepts after issuedAt + 10 + 300 seconds: the time check refuses it, the accepted ask does not run it
        AssertRefused(RemoteControlTestKit.Judge(settings, inbound, RemoteControlTestKit.Now0.AddSeconds(311), consentGiven:=True), RemoteControlRefusal.Expired)
    End Sub

    <Fact>
    Public Sub R10b_ARequestWaitingOnAnAsk_IsNotPermittedWhenItsTurnComesAfterTheControllerWasRevoked()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim granted As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask))
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance read"))

        Dim asked As RemoteControlDecision = RemoteControlTestKit.Judge(granted, inbound)
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, asked.Kind)

        ' the controller is revoked from the account while the confirmation is open: the directory change drops it and its grants
        Dim afterChange As RemoteControlSettings = granted.Reconcile(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.DirectoryWithoutController())
        Assert.Null(afterChange.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId))

        ' the person accepts: the request reaches its turn after the removal
        Dim turn As RemoteControlDecision = RemoteControlTestKit.Judge(afterChange, inbound, consentGiven:=True)
        AssertRefused(turn, RemoteControlRefusal.NotPermitted)
        Assert.False(turn.RecordInRing)

        ' the log line says so and the verb did not run
        Dim answer As RemoteControlAnswer = turn.AnswerToSend()
        Dim verb As RemoteControlVerbInfo = RemoteControlTestKit.Catalogue().TryGet("conformance read")
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, RemoteControlTestKit.ControllerName, RemoteControlTestKit.ControllerId, asked.Request, verb, answer))
        Assert.Contains("outcome=refused/not-permitted", line)
        Assert.Contains("exit=12", line)
        Assert.Contains("verb=conformance read", line)
    End Sub

    <Fact>
    Public Sub R10b_TheSwitchTurnedOffWhileWaiting_IsNotPermittedToo()
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance confirm"))
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, RemoteControlTestKit.Judge(settings, inbound).Kind)
        AssertRefused(RemoteControlTestKit.Judge(settings.WithListening(False), inbound, consentGiven:=True), RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub Reconcile_DropsAControllerThatLostItsKeyOrE2e_AndKeepsTheOthers()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked().TickController(RemoteControlTestKit.KitEntryId, "dev-2", "key-2", "Tablet")
        Dim changedKey As New List(Of RemoteControlDirectoryDevice) From {
            New RemoteControlDirectoryDevice(RemoteControlTestKit.ControllerId, "key-NEW", True),
            New RemoteControlDirectoryDevice("dev-2", "key-2", True)}
        Dim after As RemoteControlSettings = settings.Reconcile(RemoteControlTestKit.KitEntryId, changedKey)
        Assert.Null(after.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId))
        Assert.NotNull(after.Controller(RemoteControlTestKit.KitEntryId, "dev-2"))

        Dim noE2e As New List(Of RemoteControlDirectoryDevice) From {
            New RemoteControlDirectoryDevice(RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, False),
            New RemoteControlDirectoryDevice("dev-2", "key-2", True)}
        Assert.Null(settings.Reconcile(RemoteControlTestKit.KitEntryId, noE2e).Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId))
    End Sub

    <Fact>
    Public Sub Grants_AreKeptPerAccountEntry_ANotherEntryDoesNotInheritThem()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim otherEntry As New RemoteControlInbound("entry-2", New RemoteControlControllerRef(RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey), "req-1", RemoteControlRequestParser.Parse(RemoteControlTestKit.Json("status")))
        AssertRefused(RemoteControlTestKit.Judge(settings, otherEntry), RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub TickingAController_AgainWithAnotherKey_StartsFromTheDefaults()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim widened As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.LeavesMachine, RemoteControlConsent.Always))
        Assert.Same(widened, widened.TickController(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, "Phone"))
        Dim rekeyed As RemoteControlGrant = widened.TickController(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId, "key-2", "Phone").Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId)
        Assert.Equal("key-2", rekeyed.KeyId)
        Assert.False(rekeyed.IsGranted(RemoteControlRisk.LeavesMachine))
    End Sub

    <Fact>
    Public Sub R20_PerCommandGrant_PermitsGrantedVerb_AndRefusesUngrantedSiblingInSameClass()
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = DirectCast(RemoteControlTestKit.Catalogue(), RemoteControlVerbCatalogue).Verbs()
        Dim grant As RemoteControlGrant = RemoteControlGrant.EmptyController(RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, "Phone", catVerbs) _
            .WithVerb(RemoteControlTestKit.Catalogue().TryGet("status"), RemoteControlGrantLevel.Always, catVerbs)
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True).WithController(RemoteControlTestKit.KitEntryId, grant)

        Dim dStatus As RemoteControlDecision = RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status")))
        Assert.Equal(RemoteControlDecisionKind.Run, dStatus.Kind)

        Dim dGo As RemoteControlDecision = RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("go")))
        AssertRefused(dGo, RemoteControlRefusal.NotPermitted)
    End Sub

    <Fact>
    Public Sub R20_StillPermitted_ChecksSpecificVerbGrantAndConsentWindow()
        Dim cat As IRemoteControlVerbCatalogue = RemoteControlTestKit.Catalogue()
        Dim catVerbs As IReadOnlyList(Of RemoteControlVerbInfo) = DirectCast(cat, RemoteControlVerbCatalogue).Verbs()
        Dim readVerb As RemoteControlVerbInfo = cat.TryGet("conformance read")
        Dim grant As RemoteControlGrant = RemoteControlGrant.EmptyController(RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, "Phone", catVerbs) _
            .WithVerb(readVerb, RemoteControlGrantLevel.Ask, catVerbs)
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True).WithController(RemoteControlTestKit.KitEntryId, grant)
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance read"))

        Assert.True(RemoteControlJudge.StillPermitted(settings, inbound, readVerb, cat))

        Dim revoked As RemoteControlSettings = settings.WithControllerOrDrop(RemoteControlTestKit.KitEntryId,
            grant.WithVerb(readVerb, RemoteControlGrantLevel.NoAccess, catVerbs))
        Assert.False(RemoteControlJudge.StillPermitted(revoked, inbound, readVerb, cat))
    End Sub

    <Fact>
    Public Sub R20_DeviceConfirmVerb_StillRequiresOnDeviceConsent_EvenIfStoredAlways()
        Dim grant As RemoteControlGrant = RemoteControlGrant.WithVerbLevels(
            RemoteControlTestKit.ControllerId, RemoteControlTestKit.ControllerKey, "Phone",
            New Dictionary(Of String, RemoteControlGrantLevel)(StringComparer.Ordinal) From {
                {"conformance confirm", RemoteControlGrantLevel.Always}})
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True).WithController(RemoteControlTestKit.KitEntryId, grant)
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("conformance confirm"))

        Dim pending As RemoteControlDecision = RemoteControlTestKit.Judge(settings, inbound, consentGiven:=False)
        Assert.Equal(RemoteControlDecisionKind.NeedConsent, pending.Kind)

        Dim approved As RemoteControlDecision = RemoteControlTestKit.Judge(settings, inbound, consentGiven:=True)
        Assert.Equal(RemoteControlDecisionKind.Run, approved.Kind)
    End Sub

End Class
#End If
