#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Xunit

''' <summary>FMSWIN-0373 P3: the ring and the time check of REMOTE-CONTROL 0.6 rule 12 - cases R6 (a box sent twice runs once, also across a
''' restart and also when the second copy comes after ttl + 300 s from the first handling of a box whose issuedAt was ahead)
''' and R7, driven through the judge exactly as the binding drives it: judge, Begin before the verb, Complete after.</summary>
Public Class RemoteControlRingTests

    Private _runs As Integer

    ''' <summary>One request through the pipeline of the binding. The verb "runs" by counting; an ask is taken as accepted.</summary>
    Private Function Handle(ring As RemoteControlRing, settings As RemoteControlSettings, json As String, requestId As String, now As DateTimeOffset) As RemoteControlAnswer
        Dim inbound As RemoteControlInbound = RemoteControlTestKit.Inbound(json, requestId)
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(settings, inbound, now, ring)
        If decision.Kind = RemoteControlDecisionKind.NeedConsent Then decision = RemoteControlTestKit.Judge(settings, inbound, now, ring, consentGiven:=True)
        Select Case decision.Kind
            Case RemoteControlDecisionKind.Replay
                Return decision.StoredAnswer
            Case RemoteControlDecisionKind.Refuse
                Dim refusal As RemoteControlAnswer = decision.AnswerToSend()
                If decision.RecordInRing Then
                    ring.Complete(RemoteControlTestKit.ControllerId, requestId, inbound.Parsed.Request.IssuedAt, inbound.Parsed.Request.TtlSeconds, refusal)
                End If
                Return refusal
            Case Else
                Dim request As RemoteControlRequest = decision.Request
                Dim began As RemoteControlRingBegin = ring.Begin(RemoteControlTestKit.ControllerId, requestId, request.IssuedAt, request.TtlSeconds, now)
                If began = RemoteControlRingBegin.Full Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
                If began = RemoteControlRingBegin.StorageFailed Then Return RemoteControlAnswer.Failed("storage", "The request could not be recorded.")
                If began = RemoteControlRingBegin.Exists Then Return RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
                _runs += 1
                Dim answer As RemoteControlAnswer = RemoteControlAnswer.Done("{""run"":" & _runs.ToString(System.Globalization.CultureInfo.InvariantCulture) & "}")
                ring.Complete(RemoteControlTestKit.ControllerId, requestId, request.IssuedAt, request.TtlSeconds, answer)
                Return answer
        End Select
    End Function

    <Fact>
    Public Sub R6_TheSameBoxSentTwice_RunsOnce_AndIsAnsweredTwiceWithTheSameAnswer()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim json As String = RemoteControlTestKit.Json("status")
        Dim first As RemoteControlAnswer = Handle(ring, settings, json, "req-A", RemoteControlTestKit.Now0)
        Dim second As RemoteControlAnswer = Handle(ring, settings, json, "req-A", RemoteControlTestKit.Now0.AddSeconds(5))
        Assert.Equal(1, _runs)
        Assert.Equal(first.ToClearJson(), second.ToClearJson())
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0,""data"":{""run"":1}}", second.ToClearJson())
        ' another request id is another request
        Handle(ring, settings, json, "req-B", RemoteControlTestKit.Now0.AddSeconds(6))
        Assert.Equal(2, _runs)
    End Sub

    <Fact>
    Public Sub R6_TheRingIsKeptPerController_TheSameRequestIdOfAnotherControllerIsAnotherRequest()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim at As DateTimeOffset = RemoteControlTestKit.Now0
        ring.Complete("dev-A", "req-1", at, 120, RemoteControlAnswer.Done())
        Assert.NotNull(ring.TryGet("dev-A", "req-1", at))
        Assert.Null(ring.TryGet("dev-B", "req-1", at))
        ' the key cannot be forged by moving the boundary between controller and request id
        Assert.Null(ring.TryGet("dev-", "Areq-1", at))
    End Sub

    <Fact>
    Public Sub R6_AcrossARestartOfTheTarget_TheStoredAnswerIsReturnedAndNothingRunsAgain()
        Dim storage As New MemoryRemoteControlRingStorage()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim json As String = RemoteControlTestKit.Json("status")
        Dim first As RemoteControlAnswer = Handle(New RemoteControlRing(storage), settings, json, "req-A", RemoteControlTestKit.Now0)

        Dim restarted As New RemoteControlRing(storage)
        Assert.True(restarted.Load(RemoteControlTestKit.Now0.AddSeconds(30)))
        Assert.Equal(1, restarted.Count)
        Dim second As RemoteControlAnswer = Handle(restarted, settings, json, "req-A", RemoteControlTestKit.Now0.AddSeconds(30))
        Assert.Equal(1, _runs)
        Assert.Equal(first.ToClearJson(), second.ToClearJson())
    End Sub

    <Fact>
    Public Sub R6_ASecondCopyAfterTtlPlus300FromTheFirstHandling_StillGetsTheStoredAnswer_WhenIssuedAtWasAhead()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        ' the controller's clock is 200 s ahead of the target's: issuedAt = now + 200, ttl 120
        Dim ahead As DateTimeOffset = RemoteControlTestKit.Now0.AddSeconds(200)
        Dim json As String = RemoteControlTestKit.Json("status", issuedAt:=ahead, ttl:=120)
        Dim first As RemoteControlAnswer = Handle(ring, settings, json, "req-A", RemoteControlTestKit.Now0)
        Assert.Equal(1, _runs)

        ' handling + ttl + 300 = now + 420 has passed, issuedAt + ttl + 300 = now + 620 has not: the ring still answers
        Dim late As DateTimeOffset = RemoteControlTestKit.Now0.AddSeconds(500)
        Dim second As RemoteControlAnswer = Handle(ring, settings, json, "req-A", late)
        Assert.Equal(1, _runs)
        Assert.Equal(first.ToClearJson(), second.ToClearJson())

        ' from now + 620 + 1 the entry may go and the time check refuses the box anyway
        Dim gone As DateTimeOffset = RemoteControlTestKit.Now0.AddSeconds(621)
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(json, "req-A"), gone, ring)
        Assert.Equal(RemoteControlDecisionKind.Refuse, decision.Kind)
        Assert.Same(RemoteControlRefusal.Expired, decision.Refusal)
        Assert.Equal(1, ring.Prune(gone))
        Assert.Equal(0, ring.Count)
    End Sub

    <Fact>
    Public Sub R6_AnEntryIsNeverDroppedBeforeIssuedAtPlusTtlPlus300_AlsoWhenItWasHandledLongBeforeIssuedAt()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim issuedAt As DateTimeOffset = RemoteControlTestKit.Now0.AddSeconds(300)
        ring.Complete("dev-A", "req-1", issuedAt, 10, RemoteControlAnswer.Done())
        Dim keep As DateTimeOffset = issuedAt.AddSeconds(310)
        Assert.Equal(keep, ring.Entries()(0).KeepUntil)
        Assert.Equal(0, ring.Prune(keep))
        Assert.NotNull(ring.TryGet("dev-A", "req-1", keep))
        Assert.Null(ring.TryGet("dev-A", "req-1", keep.AddSeconds(1)))
        Assert.Equal(1, ring.Prune(keep.AddSeconds(1)))
    End Sub

    <Fact>
    Public Sub R6_TheEntryIsWrittenBeforeTheVerbRuns_AndAFreshRingReadsItAsRunning()
        Dim storage As New MemoryRemoteControlRingStorage()
        Dim ring As New RemoteControlRing(storage)
        Dim controller As String = RemoteControlTestKit.ControllerId
        Dim began As RemoteControlRingBegin = ring.Begin(controller, "req-1", RemoteControlTestKit.Now0, 120, RemoteControlTestKit.Now0)
        Assert.Equal(RemoteControlRingBegin.Started, began)
        Assert.Equal(1, storage.WriteCount)

        ' the target dies here, before Complete. A restart finds the request in the ring in state Running
        Dim restarted As New RemoteControlRing(storage)
        Assert.True(restarted.Load(RemoteControlTestKit.Now0))
        Dim entry As RemoteControlRingEntry = restarted.TryGet(controller, "req-1", RemoteControlTestKit.Now0)
        Assert.Equal(RemoteControlRingState.Running, entry.State)
        Assert.Null(entry.Answer)

        ' a repeat of the box is not run again and is answered busy; the Running entry itself is not overwritten by the repeat
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim decision As RemoteControlDecision = RemoteControlTestKit.Judge(settings, RemoteControlTestKit.Inbound(RemoteControlTestKit.Json("status"), "req-1"), RemoteControlTestKit.Now0, restarted)
        Assert.Equal(RemoteControlDecisionKind.Replay, decision.Kind)
        Assert.Equal(RemoteControlStatus.Busy, decision.StoredAnswer.Status)
        Assert.Equal(11, decision.StoredAnswer.ExitCode)
        Assert.Equal(RemoteControlRingBegin.Exists, restarted.Begin(controller, "req-1", RemoteControlTestKit.Now0, 120, RemoteControlTestKit.Now0))
    End Sub

    <Fact>
    Public Sub FullRing_AnswersBusy_AndNeverDropsALiveEntry_ThenAcceptsAgainWhenAnEntryExpires()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage(), 2)
        Dim now As DateTimeOffset = RemoteControlTestKit.Now0
        Assert.Equal(RemoteControlRingBegin.Started, ring.Begin("dev-A", "r1", now, 10, now))
        Assert.Equal(RemoteControlRingBegin.Started, ring.Begin("dev-A", "r2", now.AddSeconds(100), 10, now))
        Assert.Equal(RemoteControlRingBegin.Full, ring.Begin("dev-A", "r3", now, 10, now))
        Assert.Equal(2, ring.Count)
        Assert.NotNull(ring.TryGet("dev-A", "r1", now))

        ' r1 is kept until now + 310; after that its place is free, r2 (issuedAt + 100) is still live
        Dim later As DateTimeOffset = now.AddSeconds(311)
        Assert.Equal(RemoteControlRingBegin.Started, ring.Begin("dev-A", "r3", later, 10, later))
        Assert.NotNull(ring.TryGet("dev-A", "r2", later))
        Assert.Null(ring.TryGet("dev-A", "r1", later))

        Dim busy As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Busy)
        Assert.Equal(RemoteControlStatus.Busy, busy.Status)
        Assert.Equal(11, busy.ExitCode)
    End Sub

    <Fact>
    Public Sub AnUnreadableSnapshotDisablesNewEntriesAndPreservesTheFile()
        Dim storage As New MemoryRemoteControlRingStorage() With {.Text = String.Empty}
        Dim now As DateTimeOffset = RemoteControlTestKit.Now0
        Dim ring As New RemoteControlRing(storage)
        Dim refusal As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)

        Assert.False(ring.Load(now))
        Assert.Equal(RemoteControlRingBegin.StorageFailed, ring.Begin("dev-A", "r1", now, 120, now))
        Assert.False(ring.RememberRefusal("dev-A", "r2", now, 120, refusal, now))
        Assert.Equal(String.Empty, storage.Text)
        Assert.Equal(0, storage.WriteCount)
    End Sub

    <Fact>
    Public Sub RememberingRefusalsKeepsTheFirstAnswerAndRespectsCapacityAndTime()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage(), 1)
        Dim now As DateTimeOffset = RemoteControlTestKit.Now0
        Dim refusal As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument)

        Assert.Equal(RemoteControlRingBegin.Started, ring.Begin("dev-A", "r1", now, 10, now))
        Assert.True(ring.Complete("dev-A", "r1", now, 10, RemoteControlAnswer.Done()))
        Assert.True(ring.RememberRefusal("dev-A", "r1", now, 10, refusal, now))
        Assert.Equal(RemoteControlStatus.Done, ring.TryGet("dev-A", "r1", now).Answer.Status)
        Assert.False(ring.RememberRefusal("dev-A", "r2", now, 10, refusal, now))

        Dim later As DateTimeOffset = now.AddSeconds(311)
        Assert.True(ring.RememberRefusal("dev-A", "old", now, 10, refusal, later))
        Assert.Equal(0, ring.Count)
        Assert.True(ring.RememberRefusal("dev-A", "r2", later, 10, refusal, later))
        Assert.Equal("bad-argument", ring.TryGet("dev-A", "r2", later).Answer.Reason)
    End Sub

    <Fact>
    Public Sub AnEntryThatCannotBePersisted_IsNotRemembered_AndTheVerbMustNotRun()
        Dim storage As New MemoryRemoteControlRingStorage() With {.FailWrites = True}
        Dim ring As New RemoteControlRing(storage)
        Assert.Equal(RemoteControlRingBegin.StorageFailed, ring.Begin("dev-A", "r1", RemoteControlTestKit.Now0, 120, RemoteControlTestKit.Now0))
        Assert.Equal(0, ring.Count)
        storage.FailWrites = False
        Assert.Equal(RemoteControlRingBegin.Started, ring.Begin("dev-A", "r1", RemoteControlTestKit.Now0, 120, RemoteControlTestKit.Now0))
    End Sub

    <Fact>
    Public Sub ARefusalRecordedInTheRing_IsReplayed_AndNotJudgedAgainstGrantsThatWidenedSince()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim json As String = RemoteControlTestKit.Json("conformance read")
        Dim first As RemoteControlAnswer = Handle(ring, settings, json, "req-A", RemoteControlTestKit.Now0)
        Assert.Equal("not-permitted", first.Reason)

        ' the person grants the class a moment later; an operator repeats the captured box
        Dim widened As RemoteControlSettings = settings.WithController(RemoteControlTestKit.KitEntryId,
            settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId).WithClass(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Always))
        Dim replay As RemoteControlAnswer = Handle(ring, widened, json, "req-A", RemoteControlTestKit.Now0.AddSeconds(10))
        Assert.Equal("not-permitted", replay.Reason)
        Assert.Equal(0, _runs)
        ' a fresh request id is judged on its own and now runs
        Dim fresh As RemoteControlAnswer = Handle(ring, widened, json, "req-B", RemoteControlTestKit.Now0.AddSeconds(11))
        Assert.Equal(RemoteControlStatus.Done, fresh.Status)
        Assert.Equal(1, _runs)
    End Sub

    <Fact>
    Public Sub ARepeatWhileTheSwitchIsOff_IsNotPermitted_NotTheStoredAnswer()
        Dim ring As New RemoteControlRing(New MemoryRemoteControlRingStorage())
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim json As String = RemoteControlTestKit.Json("status")
        Handle(ring, settings, json, "req-A", RemoteControlTestKit.Now0)
        Dim off As RemoteControlAnswer = Handle(ring, settings.WithListening(False), json, "req-A", RemoteControlTestKit.Now0.AddSeconds(5))
        Assert.Equal("not-permitted", off.Reason)
        Assert.Equal(1, _runs)
    End Sub

    <Fact>
    Public Sub TheSnapshotRoundTripsEveryEntryAndRefusesDamagedText()
        Dim storage As New MemoryRemoteControlRingStorage()
        Dim ring As New RemoteControlRing(storage)
        ring.Begin("dev-A", "r-running", RemoteControlTestKit.Now0, 60, RemoteControlTestKit.Now0)
        ring.Complete("dev-A", "r-done", RemoteControlTestKit.Now0, 60, RemoteControlAnswer.Done("{""sample"":""conformance""}"))
        ring.Complete("dev-B", "r-refused", RemoteControlTestKit.Now0, 60, RemoteControlAnswer.FromRefusal(RemoteControlRefusal.BadArgument))

        Dim restored As New RemoteControlRing(New MemoryRemoteControlRingStorage() With {.Text = ring.ToJson()})
        Assert.True(restored.Load(RemoteControlTestKit.Now0))
        Assert.Equal(3, restored.Count)
        Assert.Equal(RemoteControlRingState.Running, restored.TryGet("dev-A", "r-running", RemoteControlTestKit.Now0).State)
        Assert.Equal("{""v"":1,""status"":""done"",""exit"":0,""data"":{""sample"":""conformance""}}", restored.TryGet("dev-A", "r-done", RemoteControlTestKit.Now0).Answer.ToClearJson())
        Assert.Equal("bad-argument", restored.TryGet("dev-B", "r-refused", RemoteControlTestKit.Now0).Answer.Reason)

        Dim damaged As New RemoteControlRing(New MemoryRemoteControlRingStorage() With {.Text = "{""v"":1,""entries"":[{""c"":""x""}]}"})
        Assert.False(damaged.Load(RemoteControlTestKit.Now0))
        Assert.Equal(0, damaged.Count)
        Dim wrongVersion As New RemoteControlRing(New MemoryRemoteControlRingStorage() With {.Text = "{""v"":2,""entries"":[]}"})
        Assert.False(wrongVersion.Load(RemoteControlTestKit.Now0))
    End Sub

    <Fact>
    Public Sub LoadDropsWhatIsPastItsKeepTime()
        Dim storage As New MemoryRemoteControlRingStorage()
        Dim ring As New RemoteControlRing(storage)
        ring.Complete("dev-A", "r1", RemoteControlTestKit.Now0, 10, RemoteControlAnswer.Done())
        Dim restarted As New RemoteControlRing(storage)
        Assert.True(restarted.Load(RemoteControlTestKit.Now0.AddSeconds(311)))
        Assert.Equal(0, restarted.Count)
    End Sub

End Class
#End If
