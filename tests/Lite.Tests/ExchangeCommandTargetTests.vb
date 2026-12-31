#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>A channel of memory: this device's id and key, the keys it trusts for senders, a directory and the frames it was asked to send.</summary>
Friend NotInheritable Class MemoryCommandChannel
    Implements IExchangeCommandChannel

    Private ReadOnly _id As String
    Private ReadOnly _scalar As Byte()
    Private ReadOnly _trusted As New Dictionary(Of String, String)(StringComparer.Ordinal)
    Private ReadOnly _sent As New List(Of ExchangeEnvelope)()

    ''' <summary>The directory as the account lists it; Nothing is "not read yet".</summary>
    Public Devices As IReadOnlyList(Of RemoteControlDirectoryDevice)

    Public Sub New(ownDeviceId As String, ownKey As ExchangeDeviceKey)
        _id = ownDeviceId
        _scalar = ownKey.ExportPrivateScalar()
    End Sub

    Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
        Get
            Return _id
        End Get
    End Property

    Public Sub Trust(deviceId As String, kem As String)
        _trusted(deviceId) = kem
    End Sub

    Public Sub Distrust(deviceId As String)
        _trusted.Remove(deviceId)
    End Sub

    Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
        Dim kem As String = Nothing
        If deviceId IsNot Nothing AndAlso _trusted.TryGetValue(deviceId, kem) Then Return kem
        Return ""
    End Function

    Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
        Return ExchangeDeviceKey.FromPrivateScalar(_scalar)
    End Function

    Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
        SyncLock _sent
            _sent.Add(env)
        End SyncLock
        Return Task.FromResult(True)
    End Function

    Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
        Return Devices
    End Function

    Public Function Sent() As List(Of ExchangeEnvelope)
        SyncLock _sent
            Return New List(Of ExchangeEnvelope)(_sent)
        End SyncLock
    End Function

End Class

''' <summary>A verb runner that counts: every run answers done with its own number, so a second run is visible in the answer.</summary>
Friend NotInheritable Class CountingRunner
    Implements IRemoteControlVerbRunner

    Public ReadOnly Runs As New List(Of String)()
    Public ReadOnly ArgsSeen As New List(Of String)()

    Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                             Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
        Dim n As Integer
        SyncLock Runs
            Runs.Add(verb)
            ArgsSeen.Add(argsJson)
            n = Runs.Count
        End SyncLock
        Return Task.FromResult(RemoteControlAnswer.Done("{""run"":" & n.ToString(Globalization.CultureInfo.InvariantCulture) & "}"))
    End Function

End Class

''' <summary>A prompt that records the question and answers at once (<see cref="Decision"/>), or waits for <see cref="Gate"/>.</summary>
Friend NotInheritable Class ScriptedPrompt
    Implements IRemoteControlConsentPrompt

    Public ReadOnly Asked As New List(Of RemoteControlConsentRequest)()
    Public ReadOnly AskedSignal As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
    Public Decision As Boolean = True
    Public Gate As TaskCompletionSource(Of Boolean)
    Public TokenCancelled As Boolean

    Public Async Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
        SyncLock Asked
            Asked.Add(request)
        End SyncLock
        AskedSignal.TrySetResult(True)
        If Gate Is Nothing Then Return Decision
        Using registration As CancellationTokenRegistration = ct.Register(Sub() TokenCancelled = True)
            ' a prompt that ignores its token: the target must not wait for it
            Return Await Gate.Task.ConfigureAwait(False)
        End Using
    End Function

End Class

Friend NotInheritable Class RecordingHooks
    Implements IExchangeSessionHooks

    Public Welcomed As Integer
    Public ReadOnly Messages As New List(Of String)()

    Public Function OnWelcomeAsync(session As ExchangeControlSession, ct As CancellationToken) As Task Implements IExchangeSessionHooks.OnWelcomeAsync
        Welcomed += 1
        Return Task.CompletedTask
    End Function

    Public Sub OnMessage(session As ExchangeControlSession, message As ExchangeEnvelope) Implements IExchangeSessionHooks.OnMessage
        Messages.Add(message.Type)
    End Sub

End Class

''' <summary>One target with a controller device, both holding real keys, wired through the real sealed boxes. The controller side seals the
''' requests and opens the answers exactly as a remote controller does.</summary>
Friend NotInheritable Class CommandRig
    Implements IDisposable

    Friend Const TargetId As String = "dev-target-1"
    Friend Const ControllerId As String = RemoteControlTestKit.ControllerId

    Public ReadOnly TargetKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
    Public ReadOnly ControllerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
    Public ReadOnly Channel As MemoryCommandChannel
    Public ReadOnly CommandSwitch As ExchangeMemoryCommandSwitch
    Public ReadOnly Prompt As New ScriptedPrompt()
    Public ReadOnly ExchangeLog As New List(Of String)()
    Public Store As IRemoteControlStore = New MemoryRemoteControlStore()
    Public RingStorage As IRemoteControlRingStorage = New MemoryRemoteControlRingStorage()
    Public PersonLog As IRemoteControlLogSink = New MemoryRemoteControlLogSink()
    Public Runner As New CountingRunner()
    Public Ring As RemoteControlRing
    Public Ports As ExchangeCommandPorts
    Public Target As ExchangeCommandTarget
    Public Now As DateTimeOffset = RemoteControlTestKit.Now0
    Public ConsentWindow As TimeSpan = TimeSpan.FromSeconds(60)

    Public Sub New(Optional tick As Boolean = True, Optional switchOn As Boolean = True)
        Channel = New MemoryCommandChannel(TargetId, TargetKey)
        Channel.Trust(ControllerId, ControllerKey.Kem)
        CommandSwitch = New ExchangeMemoryCommandSwitch(switchOn)
        If tick Then Store.Save(RemoteControlSettings.Off.TickController(RemoteControlTestKit.KitEntryId, ControllerId, ControllerKey.Kem, RemoteControlTestKit.ControllerName))
        Rebuild()
    End Sub

    ''' <summary>A new ring over the same storage and a new target: what a restart of the program does.</summary>
    Public Sub Rebuild()
        If Target IsNot Nothing Then Target.Dispose()
        Ring = New RemoteControlRing(RingStorage)
        Ports = New ExchangeCommandPorts() With {
            .Store = Store, .Ring = Ring, .PersonLog = PersonLog, .Catalogue = RemoteControlTestKit.Catalogue(), .Switch = CommandSwitch,
            .Runner = Runner, .Prompt = Prompt, .Clock = Function() Now, .Log = Sub(line) ExchangeLog.Add(line), .ConsentWindow = ConsentWindow}
        Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, Ports)
    End Sub

    Public Sub Restart()
        Runner = New CountingRunner()
        Rebuild()
    End Sub

    ''' <summary>The `command-request` the controller would send. The optional members build the frames of case R8.</summary>
    Public Function Frame(json As String, requestId As String, Optional sender As ExchangeDeviceKey = Nothing, Optional senderId As String = ControllerId,
                          Optional boxRequestId As String = Nothing, Optional clearFrom As String = Nothing) As ExchangeEnvelope
        Dim recipients As New List(Of ExchangeSealedRecipient) From {New ExchangeSealedRecipient(TargetId, TargetKey.Kem)}
        Dim sealResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(Encoding.UTF8.GetBytes(json), ExchangeSealedContext.Command(If(boxRequestId, requestId)),
                                                                       senderId, If(sender, ControllerKey), recipients)
        Assert.True(sealResult.Succeeded)
        Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
        env.SetText("fromDeviceId", If(clearFrom, ControllerId)).SetText("toDeviceId", TargetId).SetText("requestId", requestId).SetRecord("box", sealResult.Box.ToJson())
        Return env
    End Function

    Public Function Raw(requestId As String, boxJson As String) As ExchangeEnvelope
        Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.CommandRequest)
        env.SetText("fromDeviceId", ControllerId).SetText("toDeviceId", TargetId).SetText("requestId", requestId).SetRecord("box", boxJson)
        Return env
    End Function

    Public Async Function SendAsync(frame As ExchangeEnvelope) As Task
        Await Target.HandleRequestAsync(Channel, frame, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15))
    End Function

    Public Function Answers(requestId As String) As Integer
        Return Channel.Sent().Where(Function(e) e.Text("requestId") = requestId).Count()
    End Function

    ''' <summary>The answer the controller reads: the sent `command-result` opened with the controller's key and the context
    ''' command-result:requestId.</summary>
    Public Function AnswerOf(requestId As String, Optional index As Integer = 0) As RemoteControlAnswer
        Dim env As ExchangeEnvelope = Channel.Sent().Where(Function(e) e.Text("requestId") = requestId).ElementAt(index)
        Dim box As ExchangeSealedBox = Nothing
        Assert.True(ExchangeSealedBox.TryParse(env.Record("box"), box))
        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(box, ControllerId, ControllerKey, ExchangeSealedContext.CommandResult(requestId),
                                                                         Function(id As String) If(id = TargetId, TargetKey.Kem, ""))
        Assert.True(opened.Succeeded)
        Dim answer As RemoteControlAnswer = Nothing
        Assert.True(RemoteControlAnswer.TryParse(Encoding.UTF8.GetString(opened.Payload), answer))
        Return answer
    End Function

    Public Function LogLines() As IReadOnlyList(Of String)
        Dim memory As MemoryRemoteControlLogSink = TryCast(PersonLog, MemoryRemoteControlLogSink)
        If memory IsNot Nothing Then Return memory.Tail(100)
        Return DirectCast(PersonLog, ExchangeCommandLogFile).Tail(100)
    End Function

    ''' <summary>Grants the class to the ticked controller with the consent given.</summary>
    Public Sub Grant(risk As RemoteControlRisk, consent As RemoteControlConsent)
        Dim level As RemoteControlGrantLevel = If(consent = RemoteControlConsent.Always, RemoteControlGrantLevel.Always, RemoteControlGrantLevel.Ask)
        Dim verbs As IEnumerable(Of RemoteControlVerbInfo) = DirectCast(Ports.Catalogue, RemoteControlVerbCatalogue).Verbs()
        Assert.True(Target.UpdateSettings(Function(s) s.WithController(RemoteControlTestKit.KitEntryId, s.Controller(RemoteControlTestKit.KitEntryId, ControllerId).WithClassLevel(risk, level, verbs))))
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        If Target IsNot Nothing Then Target.Dispose()
        TargetKey.Dispose()
        ControllerKey.Dispose()
    End Sub

End Class

''' <summary>FMSWIN-0373 P4: the binding of the REMOTE-CONTROL 0.6 decision core to the exchange control stream. Each fact is named after the
''' case of the contract's section 4 it holds (R1b, R2, R3, R5, R6, R7, R8, R10a, R10b, sealed-failed) and drives the target with in-memory
''' ports and the real sealed boxes between two real device keys. The storage facts use real files in a folder of their own.</summary>
Public Class ExchangeCommandTargetTests

    Private Shared Function Json(verb As String, Optional args As String = "{}") As String
        Return RemoteControlTestKit.Json(verb, args)
    End Function

    Private Shared Function Tmp() As String
        Return Path.Combine(Path.GetTempPath(), "fms-cmd-" & Guid.NewGuid().ToString("N"))
    End Function

    Private Shared Sub Wipe(folder As String)
        Try
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ' ------------------------------------------------------------------ R1b, R2, R3, R5, R7

    <Fact>
    Public Async Function R1b_TheSwitchIsOff_AnswersNotPermitted_RunsNothing_AndTheLogHasTheLine() As Task
        Using rig As New CommandRig(switchOn:=False)
            Await rig.SendAsync(rig.Frame(Json("status"), "req-r1b"))
            Assert.Empty(rig.Runner.Runs)
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-r1b")
            Assert.Equal(RemoteControlStatus.Refused, answer.Status)
            Assert.Equal("not-permitted", answer.Reason)
            Assert.Equal(12, answer.ExitCode)
            Dim lines As IReadOnlyList(Of String) = rig.LogLines()
            Assert.Single(lines)
            Assert.Contains("verb=status", lines(0))
            Assert.Contains("outcome=refused/not-permitted", lines(0))
            Assert.Contains("(" & CommandRig.ControllerId & ")", lines(0))
            Assert.Equal(0, rig.Ring.Count)    ' rule 8: nothing else happens, nothing is recorded
        End Using
    End Function

    <Fact>
    Public Async Function R1b_TurningTheSwitchOn_TakesEffectAtOnce_WithoutTouchingTheStoredGrants() As Task
        Using rig As New CommandRig(switchOn:=False)
            Await rig.SendAsync(rig.Frame(Json("status"), "req-1"))
            Assert.Equal("not-permitted", rig.AnswerOf("req-1").Reason)
            rig.CommandSwitch.SetForTest(True)
            Await rig.SendAsync(rig.Frame(Json("status"), "req-2"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-2").Status)
            Assert.Single(rig.Runner.Runs)
            ' the file never says "on": the switch is the program's, not the file's
            Assert.False(rig.Store.Load().ListeningOn)
        End Using
    End Function

    <Fact>
    Public Async Function R2_ANewControllerThatIsNotTicked_IsNotPermitted() As Task
        Using rig As New CommandRig(tick:=False)
            Await rig.SendAsync(rig.Frame(Json("status"), "req-r2a"))
            Assert.Empty(rig.Runner.Runs)
            Assert.Equal("not-permitted", rig.AnswerOf("req-r2a").Reason)
            Dim lines As IReadOnlyList(Of String) = rig.LogLines()
            Assert.Single(lines)
            Assert.Contains("outcome=refused/not-permitted", lines(0))
        End Using
    End Function

    <Fact>
    Public Async Function R2_TickedWithTheDefaults_StatusIsDoneWithNobodyConfirming_AReadingVerbIsNotPermitted() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Frame(Json("status"), "req-s"))
            Dim done As RemoteControlAnswer = rig.AnswerOf("req-s")
            Assert.Equal(RemoteControlStatus.Done, done.Status)
            Assert.Equal(0, done.ExitCode)
            Assert.Equal("{""run"":1}", done.DataJson)
            Assert.Empty(rig.Prompt.Asked)

            Await rig.SendAsync(rig.Frame(Json("conformance read"), "req-read"))
            Assert.Equal("not-permitted", rig.AnswerOf("req-read").Reason)
            Assert.Equal(New String() {"status"}, rig.Runner.Runs.ToArray())
            Assert.Empty(rig.Prompt.Asked)
        End Using
    End Function

    <Fact>
    Public Async Function R2_OnceTheClassIsGranted_ItAsksOnTheTarget_AndRunsOnlyWhenAccepted() As Task
        Using rig As New CommandRig()
            rig.Grant(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask)
            Await rig.SendAsync(rig.Frame(Json("conformance read"), "req-ok"))
            Assert.Single(rig.Prompt.Asked)
            Dim question As RemoteControlConsentRequest = rig.Prompt.Asked(0)
            Assert.Equal("conformance read", question.Verb)
            Assert.Equal(RemoteControlTestKit.ControllerName, question.ControllerDeviceName)   ' the target's own list, not the controller's word
            Assert.Equal(CommandRig.ControllerId, question.ControllerDeviceId)
            Assert.Equal(RemoteControlRisk.ReadsUserData, question.Risk)
            Assert.Equal("{}", question.ArgsJson)
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-ok").Status)
            Assert.Equal(New String() {"conformance read"}, rig.Runner.Runs.ToArray())

            rig.Prompt.Decision = False
            Await rig.SendAsync(rig.Frame(Json("conformance read"), "req-no"))
            Dim declined As RemoteControlAnswer = rig.AnswerOf("req-no")
            Assert.Equal("declined", declined.Reason)
            Assert.Equal(16, declined.ExitCode)
            Assert.Single(rig.Runner.Runs)
            ' the same box again is answered from the ring: it is not asked a second time
            Await rig.SendAsync(rig.Frame(Json("conformance read"), "req-no"))
            Assert.Equal(2, rig.Prompt.Asked.Count)
            Assert.Equal("declined", rig.AnswerOf("req-no", 1).Reason)
        End Using
    End Function

    <Fact>
    Public Async Function R3_AVerbThatConfirmsOnTheDevice_AsksEvenUnderAlways_AndNoAnswerInTheWindowIsDeclined() As Task
        Using rig As New CommandRig()
            ' under the defaults safe is `always`, yet `conformance confirm` asks
            Await rig.SendAsync(rig.Frame(Json("conformance confirm"), "req-c1"))
            Assert.Single(rig.Prompt.Asked)
            Assert.Equal(RemoteControlConfirm.Device, rig.Prompt.Asked(0).Confirm)
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-c1").Status)

            ' nobody answers: the prompt waits on a gate and ignores its token; the window is shortened for the test
            rig.ConsentWindow = TimeSpan.FromMilliseconds(120)
            rig.Rebuild()
            rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim before As Integer = rig.Runner.Runs.Count
            Await rig.SendAsync(rig.Frame(Json("conformance confirm"), "req-c2"))
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-c2")
            Assert.Equal(RemoteControlStatus.Refused, answer.Status)
            Assert.Equal("declined", answer.Reason)
            Assert.Equal(16, answer.ExitCode)
            Assert.Equal(before, rig.Runner.Runs.Count)
            Assert.True(rig.Prompt.TokenCancelled, "the question is withdrawn when the window is over")
        End Using
    End Function

    <Fact>
    Public Async Function R5_AnArgsMemberTheVerbDoesNotHave_IsBadArgument_AndNothingRuns() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Frame(Json("status", "{""surprise"":1}"), "req-r5"))
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-r5")
            Assert.Equal("bad-argument", answer.Reason)
            Assert.Equal(10, answer.ExitCode)
            Assert.Empty(rig.Runner.Runs)
            Dim line As String = rig.LogLines().Single()
            Assert.Contains("unknownArgs=1", line)
            Assert.DoesNotContain("surprise", line)     ' a name the verb does not have is counted, never printed
        End Using
    End Function

    <Fact>
    Public Async Function R5_TheArgumentsReachTheRunnerAsOneObject_AndTheLogPrintsNamesNeverValues() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Frame(Json("go", "{""target"":""secret-place"",""mode"":""fast""}"), "req-go"))
            Assert.Equal("{""target"":""secret-place"",""mode"":""fast""}", rig.Runner.ArgsSeen.Single())
            Dim line As String = rig.LogLines().Single()
            Assert.Contains("args=target,mode", line)
            Assert.DoesNotContain("secret-place", line)
        End Using
    End Function

    <Fact>
    Public Async Function R7_ARequestOutsideItsWindow_OrMoreThan300sAhead_IsExpired() As Task
        Using rig As New CommandRig()
            Dim old As String = RemoteControlTestKit.Json("status", "{}", RemoteControlTestKit.Now0.AddSeconds(-2000), 120)
            Await rig.SendAsync(rig.Frame(old, "req-old"))
            Assert.Equal("expired", rig.AnswerOf("req-old").Reason)
            Assert.Equal(2, rig.AnswerOf("req-old").ExitCode)
            Dim ahead As String = RemoteControlTestKit.Json("status", "{}", RemoteControlTestKit.Now0.AddSeconds(400), 120)
            Await rig.SendAsync(rig.Frame(ahead, "req-ahead"))
            Assert.Equal("expired", rig.AnswerOf("req-ahead").Reason)
            Assert.Empty(rig.Runner.Runs)
        End Using
    End Function

    ' ------------------------------------------------------------------ R6

    <Fact>
    Public Async Function R6_TheSameBoxSentTwice_RunsOnce_AndIsAnsweredTwiceWithTheSameAnswer_AlsoAfterARestart() As Task
        Using rig As New CommandRig()
            Dim frame As ExchangeEnvelope = rig.Frame(Json("status"), "req-r6")
            Await rig.SendAsync(frame)
            Await rig.SendAsync(frame)
            Assert.Single(rig.Runner.Runs)
            Assert.Equal(2, rig.Answers("req-r6"))
            Dim first As RemoteControlAnswer = rig.AnswerOf("req-r6", 0)
            Dim second As RemoteControlAnswer = rig.AnswerOf("req-r6", 1)
            Assert.Equal(first.ToClearJson(), second.ToClearJson())
            Assert.Equal("{""v"":1,""status"":""done"",""exit"":0,""data"":{""run"":1}}", second.ToClearJson())
            ' every answer is sealed anew: the same clear text never travels as the same box
            Dim boxes As List(Of String) = rig.Channel.Sent().Select(Function(e) e.Record("box")).ToList()
            Assert.NotEqual(boxes(0), boxes(1))

            ' a restart of the program: a new ring over the stored snapshot, a runner that must stay unused
            rig.Restart()
            Await rig.SendAsync(frame)
            Assert.Empty(rig.Runner.Runs)
            Assert.Equal(3, rig.Answers("req-r6"))
            Assert.Equal(first.ToClearJson(), rig.AnswerOf("req-r6", 2).ToClearJson())
            Assert.Equal(3, rig.LogLines().Count)       ' one line per request that opened, a replay included
        End Using
    End Function

    <Fact>
    Public Async Function R6_OnDisk_AfterARestart_TheStoredAnswerIsSentAgain_AndTheVerbDoesNotRunTwice() As Task
        Dim folder As String = Tmp()
        Try
            Using rig As New CommandRig(tick:=False)
                Dim files As New ExchangeCommandSettingsStore(folder)
                files.Save(RemoteControlSettings.Off.TickController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId, rig.ControllerKey.Kem, RemoteControlTestKit.ControllerName))
                rig.Store = files
                rig.RingStorage = New ExchangeCommandRingFile(folder)
                rig.PersonLog = New ExchangeCommandLogFile(folder)
                rig.Rebuild()

                Dim frame As ExchangeEnvelope = rig.Frame(Json("status"), "req-disk")
                Await rig.SendAsync(frame)
                Assert.Single(rig.Runner.Runs)
                Assert.True(File.Exists(Path.Combine(folder, ExchangeCommandFiles.RingFileName)))

                rig.Restart()
                Await rig.SendAsync(frame)
                Assert.Empty(rig.Runner.Runs)
                Assert.Equal(rig.AnswerOf("req-disk", 0).ToClearJson(), rig.AnswerOf("req-disk", 1).ToClearJson())
                Assert.Equal(2, rig.LogLines().Count)
                Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
            End Using
        Finally
            Wipe(folder)
        End Try
    End Function

    <Fact>
    Public Async Function R6_ARingThatCannotBeWritten_MeansTheVerbIsNotRun_AndTheAnswerIsFailed() As Task
        Using rig As New CommandRig()
            DirectCast(rig.RingStorage, MemoryRemoteControlRingStorage).FailWrites = True
            Await rig.SendAsync(rig.Frame(Json("status"), "req-full"))
            Assert.Empty(rig.Runner.Runs)
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-full")
            Assert.Equal(RemoteControlStatus.Failed, answer.Status)
            Assert.NotEqual(0, answer.ExitCode)
        End Using
    End Function

    ' ------------------------------------------------------------------ R8 and sealed-failed

    <Fact>
    Public Async Function R8_ABoxSealedByADeviceWhoseKeyChanged_IsNeverRun_HasNoAnswer_AndIsLoggedSealedFailed() As Task
        Using rig As New CommandRig()
            Using impostor As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                ' the controller's device id, another key: not the key this entry trusts for it
                Await rig.SendAsync(rig.Frame(Json("status"), "req-r8a", sender:=impostor))
            End Using
            Assert.Empty(rig.Runner.Runs)
            Assert.Equal(0, rig.Answers("req-r8a"))
            Dim line As String = rig.LogLines().Single()
            Assert.Contains("outcome=sealed-failed", line)
            Assert.Contains("unverified (" & CommandRig.ControllerId & ")", line)
        End Using
    End Function

    <Fact>
    Public Async Function R8_ABoxMovedToAnotherRequestId_IsNeverRun_AndHasNoAnswer() As Task
        Using rig As New CommandRig()
            ' sealed for req-one, delivered as req-two: the context the reader builds does not match
            Await rig.SendAsync(rig.Frame(Json("status"), "req-two", boxRequestId:="req-one"))
            Assert.Empty(rig.Runner.Runs)
            Assert.Equal(0, rig.Answers("req-two"))
            Assert.Contains("outcome=sealed-failed", rig.LogLines().Single())
        End Using
    End Function

    <Fact>
    Public Async Function R8_AFrameWhoseFromDeviceIdDiffersFromTheBoxFrom_IsNeverRun_AndTheClearIdIsLoggedUnverified() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Frame(Json("status"), "req-r8c", clearFrom:="dev-other"))
            Assert.Empty(rig.Runner.Runs)
            Assert.Equal(0, rig.Answers("req-r8c"))
            Dim line As String = rig.LogLines().Single()
            Assert.Contains("outcome=sealed-failed", line)
            Assert.Contains("unverified (dev-other)", line)
        End Using
    End Function

    <Fact>
    Public Async Function SealedFailed_ABoxThatDoesNotParse_OrAFrameWithoutUsableIds_IsDroppedWithNoAnswer() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Raw("req-junk", "{""not"":""a box""}"))
            Assert.Equal(0, rig.Answers("req-junk"))
            Assert.Contains("outcome=sealed-failed", rig.LogLines().Single())

            ' a request id the relay would never forward is dropped before anything is opened, and is not a log line of an opened request
            Dim before As Integer = rig.LogLines().Count
            Await rig.SendAsync(rig.Frame(Json("status"), "bad id with spaces"))
            Assert.Equal(before, rig.LogLines().Count)
            Assert.Empty(rig.Runner.Runs)
            Assert.Empty(rig.Channel.Sent())
        End Using
    End Function

    <Fact>
    Public Sub RequestIdForm_IsTheRelaysRule_OneToSixtyFourOfLettersDigitsUnderscoreAndHyphen()
        Assert.True(ExchangeCommandTarget.IsValidRequestId("a"))
        Assert.True(ExchangeCommandTarget.IsValidRequestId("Req_01-xY"))
        Assert.True(ExchangeCommandTarget.IsValidRequestId(New String("a"c, 64)))
        Assert.False(ExchangeCommandTarget.IsValidRequestId(New String("a"c, 65)))
        Assert.False(ExchangeCommandTarget.IsValidRequestId(""))
        Assert.False(ExchangeCommandTarget.IsValidRequestId(Nothing))
        Assert.False(ExchangeCommandTarget.IsValidRequestId("a b"))
        Assert.False(ExchangeCommandTarget.IsValidRequestId("a/b"))
    End Sub

    <Fact>
    Public Async Function TheAnswer_IsSealedToTheControllerAlone_WithTheResultContext_AndAddressedByTheBoxFrom() As Task
        Using rig As New CommandRig()
            Await rig.SendAsync(rig.Frame(Json("status"), "req-seal"))
            Dim env As ExchangeEnvelope = rig.Channel.Sent().Single()
            Assert.True(env.Is(ExchangeEnvelopeTypes.CommandResult))
            Assert.Equal(CommandRig.ControllerId, env.Text("toDeviceId"))
            Assert.Equal("req-seal", env.Text("requestId"))
            Assert.Equal("", env.Text("fromDeviceId"))      ' the relay adds it
            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(env.Record("box"), box))
            Assert.Equal(CommandRig.TargetId, box.FromDeviceId)
            Assert.Equal(rig.TargetKey.Kem, box.FromKey)
            Assert.Single(box.Keys)
            Assert.Equal(CommandRig.ControllerId, box.Keys(0).ToDeviceId)
            Dim trust As Func(Of String, String) = Function(id As String) If(id = CommandRig.TargetId, rig.TargetKey.Kem, "")
            ' the wrong place (the request context) and the wrong reader (the target itself) open nothing
            Assert.False(ExchangeSealedBoxes.Open(box, CommandRig.ControllerId, rig.ControllerKey, ExchangeSealedContext.Command("req-seal"), trust).Succeeded)
            Assert.Equal(ExchangeSealedOpenOutcome.NoEntry, ExchangeSealedBoxes.Open(box, CommandRig.TargetId, rig.TargetKey, ExchangeSealedContext.CommandResult("req-seal"), trust).Outcome)
            Assert.True(ExchangeSealedBoxes.Open(box, CommandRig.ControllerId, rig.ControllerKey, ExchangeSealedContext.CommandResult("req-seal"), trust).Succeeded)
        End Using
    End Function

    ' ------------------------------------------------------------------ R10a, R10b

    <Fact>
    Public Sub R10a_ADirectoryChange_DropsAControllerThatIsGone_ChangedItsKey_OrLostE2e_WithItsGrants()
        Using rig As New CommandRig()
            Dim entry As String = RemoteControlTestKit.KitEntryId
            Assert.True(rig.Target.UpdateSettings(Function(s) s.TickController(entry, "dev-gone", "kem-gone", "Gone").TickController(entry, "dev-rekeyed", "kem-old", "Rekeyed") _
                                                  .TickController(entry, "dev-noe2e", "kem-e2e", "No e2e").TickController(entry, "dev-kept", "kem-kept", "Kept")))

            ' the directory was not read: reconciling against nothing would drop everyone
            rig.Channel.Devices = Nothing
            Dim saves As Integer = DirectCast(rig.Store, MemoryRemoteControlStore).SaveCount
            Assert.False(rig.Target.OnDirectoryChanged(rig.Channel))
            Assert.Equal(5, rig.Target.Snapshot().Controllers(entry).Count)
            Assert.Equal(saves, DirectCast(rig.Store, MemoryRemoteControlStore).SaveCount)

            rig.Channel.Devices = New List(Of RemoteControlDirectoryDevice) From {
                New RemoteControlDirectoryDevice(CommandRig.ControllerId, rig.ControllerKey.Kem, True),
                New RemoteControlDirectoryDevice("dev-rekeyed", "kem-new", True),
                New RemoteControlDirectoryDevice("dev-noe2e", "kem-e2e", False),
                New RemoteControlDirectoryDevice("dev-kept", "kem-kept", True)}
            Assert.True(rig.Target.OnDirectoryChanged(rig.Channel))
            Dim after As RemoteControlSettings = rig.Target.Snapshot()
            Assert.NotNull(after.Controller(entry, CommandRig.ControllerId))
            Assert.NotNull(after.Controller(entry, "dev-kept"))
            Assert.Null(after.Controller(entry, "dev-gone"))
            Assert.Null(after.Controller(entry, "dev-rekeyed"))
            Assert.Null(after.Controller(entry, "dev-noe2e"))
            Assert.Equal(2, after.Controllers(entry).Count)

            ' the same directory again changes nothing and saves nothing
            saves = DirectCast(rig.Store, MemoryRemoteControlStore).SaveCount
            Assert.True(rig.Target.OnDirectoryChanged(rig.Channel))
            Assert.Equal(saves, DirectCast(rig.Store, MemoryRemoteControlStore).SaveCount)
        End Using
    End Sub

    <Fact>
    Public Async Function R10a_ABoxOfTheRemovedController_EitherDoesNotOpen_OrOpensAndIsNotPermitted_AVerbRunsInNeitherCase() As Task
        Using rig As New CommandRig()
            rig.Channel.Devices = New List(Of RemoteControlDirectoryDevice) From {New RemoteControlDirectoryDevice("dev-other", "kem-other", True)}
            Assert.True(rig.Target.OnDirectoryChanged(rig.Channel))
            Assert.Null(rig.Target.Snapshot().Controller(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))

            ' the entry still trusts the key (the device may still be listed): the box opens and is not-permitted
            Await rig.SendAsync(rig.Frame(Json("status"), "req-after-1"))
            Assert.Equal("not-permitted", rig.AnswerOf("req-after-1").Reason)

            ' the entry no longer trusts it: the box does not open, no answer, sealed-failed
            rig.Channel.Distrust(CommandRig.ControllerId)
            Await rig.SendAsync(rig.Frame(Json("status"), "req-after-2"))
            Assert.Equal(0, rig.Answers("req-after-2"))
            Assert.Empty(rig.Runner.Runs)
            Dim lines As IReadOnlyList(Of String) = rig.LogLines()
            Assert.Equal(2, lines.Count)
            Assert.Contains("outcome=refused/not-permitted", lines(0))
            Assert.Contains("outcome=sealed-failed", lines(1))
        End Using
    End Function

    <Fact>
    Public Async Function R10b_AnAskIsOpen_TheControllerIsRemovedMeanwhile_TheAcceptedRequestIsNotPermitted_AndNothingRan() As Task
        Using rig As New CommandRig()
            rig.Grant(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask)
            rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim handled As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(Json("conformance read"), "req-r10b"), CancellationToken.None)
            Await rig.Prompt.AskedSignal.Task.WaitAsync(TimeSpan.FromSeconds(15))

            ' while the confirmation is open the controller is revoked from the account
            rig.Channel.Devices = New List(Of RemoteControlDirectoryDevice) From {New RemoteControlDirectoryDevice("dev-other", "kem-other", True)}
            Assert.True(rig.Target.OnDirectoryChanged(rig.Channel))
            rig.Prompt.Gate.SetResult(True)
            Await handled.WaitAsync(TimeSpan.FromSeconds(15))

            Assert.Empty(rig.Runner.Runs)
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-r10b")
            Assert.Equal("not-permitted", answer.Reason)
            Assert.Equal(12, answer.ExitCode)
            Dim line As String = rig.LogLines().Single()
            Assert.Contains("controller=" & RemoteControlTestKit.ControllerName, line)
            Assert.Contains("outcome=refused/not-permitted", line)
        End Using
    End Function

    <Fact>
    Public Async Function R10b_AcceptingAnOpenQuestionRechecksLiveTrustEvenWithTheStoredGrant() As Task
        Using rig As New CommandRig()
            rig.Grant(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask)
            rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim handled As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(Json("conformance read"), "req-trust"), CancellationToken.None)
            Await rig.Prompt.AskedSignal.Task.WaitAsync(TimeSpan.FromSeconds(15))

            rig.Channel.Distrust(CommandRig.ControllerId)
            rig.Prompt.Gate.SetResult(True)
            Await handled.WaitAsync(TimeSpan.FromSeconds(15))

            Assert.Empty(rig.Runner.Runs)
            Assert.Equal("not-permitted", rig.AnswerOf("req-trust").Reason)
            Assert.Contains("outcome=refused/not-permitted", rig.LogLines().Single())
        End Using
    End Function

    ' ------------------------------------------------------------------ order

    <Fact>
    Public Async Function Order_AnAskHoldsTheQueue_AndRequestsAreHandledOneAtATimeInTheOrderTheyArrived() As Task
        Using rig As New CommandRig()
            rig.Grant(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask)
            rig.Prompt.Gate = New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            Dim first As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(Json("conformance read"), "req-q1"), CancellationToken.None)
            Dim second As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(Json("status"), "req-q2"), CancellationToken.None)
            Await rig.Prompt.AskedSignal.Task.WaitAsync(TimeSpan.FromSeconds(15))
            Await Task.WhenAny(second, Task.Delay(300))
            Assert.False(second.IsCompleted, "a later request waits for the open ask")
            Assert.Empty(rig.Runner.Runs)
            Assert.Empty(rig.Channel.Sent())

            rig.Prompt.Gate.SetResult(True)
            Await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(15))
            Assert.Equal(New String() {"conformance read", "status"}, rig.Runner.Runs.ToArray())
            Dim sent As List(Of ExchangeEnvelope) = rig.Channel.Sent()
            Assert.Equal("req-q1", sent(0).Text("requestId"))
            Assert.Equal("req-q2", sent(1).Text("requestId"))
        End Using
    End Function

    ' ------------------------------------------------------------------ hooks and the session adapter

    <Fact>
    Public Async Function Hooks_RouteACommandRequestToTheTarget_AndEveryOtherFrameAndTheWelcomeToTheInnerHooks() As Task
        Using rig As New CommandRig()
            Dim inner As New RecordingHooks()
            Dim hooks As New ExchangeCommandHooks(rig.Target, inner)
            Dim session As New ExchangeControlSession(New ExchangeControlOptions(), hooks)

            hooks.OnMessage(session, New ExchangeEnvelope(ExchangeEnvelopeTypes.ScheduleRequest))
            Assert.Equal(New String() {ExchangeEnvelopeTypes.ScheduleRequest}, inner.Messages.ToArray())
            Await hooks.OnWelcomeAsync(session, CancellationToken.None)
            Assert.Equal(1, inner.Welcomed)
            Await New ExchangeCommandHooks(rig.Target).OnWelcomeAsync(session, CancellationToken.None)

            ' a session with no id and no key of its own opens nothing: the frame reaches the target, which logs it sealed-failed
            hooks.OnMessage(session, rig.Frame(Json("status"), "req-hook"))
            Dim waited As Integer = 0
            While rig.LogLines().Count = 0 AndAlso waited < 500
                Await Task.Delay(10)
                waited += 1
            End While
            Assert.Contains("outcome=sealed-failed", rig.LogLines().Single())
            Assert.Single(inner.Messages)       ' the command frame did not go to the inner hooks

            ' a session whose directory was not read reconciles nothing
            Assert.False(rig.Target.OnDirectoryChanged(session))
        End Using
    End Function

    ' ------------------------------------------------------------------ the files

    <Fact>
    Public Sub Storage_ReadingCreatesNothing_NotTheFolderAndNotAFile()
        Dim folder As String = Tmp()
        Try
            Dim settings As New ExchangeCommandSettingsStore(folder)
            Dim ring As New ExchangeCommandRingFile(folder)
            Dim log As New ExchangeCommandLogFile(folder)
            Assert.Equal(0, settings.Load().EntryIds.Count)
            Assert.False(settings.Load().ListeningOn)
            Assert.Null(ring.Read())
            Assert.Empty(log.Tail(10))
            Assert.True(New RemoteControlRing(ring).Load(RemoteControlTestKit.Now0))
            Assert.False(Directory.Exists(folder), "a read made the folder")
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_TheGrantsFileNeverCarriesTheSwitch_ADamagedOrOversizedFileReadsAsNobodyTicked()
        Dim folder As String = Tmp()
        Try
            Dim store As New ExchangeCommandSettingsStore(folder)
            store.Save(RemoteControlTestKit.Ticked())        ' the listening member of what is handed in is on
            Dim text As String = File.ReadAllText(store.FilePath)
            Assert.Contains("""listening"":false", text)
            Assert.Equal(1, store.Load().Controllers(RemoteControlTestKit.KitEntryId).Count)

            ' a copied or hand-edited file that says "on" opens nothing
            File.WriteAllText(store.FilePath, text.Replace("""listening"":false", """listening"":true"))
            Assert.False(store.Load().ListeningOn)
            Assert.Equal(1, store.Load().Controllers(RemoteControlTestKit.KitEntryId).Count)

            File.WriteAllText(store.FilePath, "this is not json")
            Assert.Equal(0, store.Load().EntryIds.Count)
            File.WriteAllBytes(store.FilePath, New Byte(ExchangeCommandSettingsStore.MaxBytes) {})
            Assert.Equal(0, store.Load().EntryIds.Count)
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_AGrantsFileThatCannotBeWritten_FailsTheSaveAndKeepsTheTarget_Running()
        Dim blocker As String = Tmp()
        Try
            File.WriteAllText(blocker, "a file where the folder should be")
            Using rig As New CommandRig()
                rig.Store = New ExchangeCommandSettingsStore(blocker)
                rig.Rebuild()
                Assert.False(rig.Target.UpdateSettings(Function(s) s.TickController("e", "d", "k", "n")))
                Assert.Contains("grants could not be saved", rig.ExchangeLog.Single())
            End Using
        Finally
            Try
                If File.Exists(blocker) Then File.Delete(blocker)
            Catch ex As IOException
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub Storage_TheRingFile_IsProtectedForTheUser_RoundTrips_AndLeavesNoTemporaryFile()
        Dim folder As String = Tmp()
        Try
            Dim ring As New ExchangeCommandRingFile(folder)
            Dim snapshot As String = "{""marker"":""plain-answer-marker-0373""}"
            ring.Write(snapshot)
            Assert.Equal(snapshot, ring.Read())
            Dim raw As Byte() = File.ReadAllBytes(ring.FilePath)
            Assert.DoesNotContain("plain-answer-marker-0373", Encoding.UTF8.GetString(raw))
            ring.Write("{}")
            Assert.Equal("{}", ring.Read())
            Assert.Single(Directory.GetFiles(folder))

            ' An unreadable file must never be treated as a new ring.
            File.WriteAllBytes(ring.FilePath, New Byte() {1, 2, 3, 4, 5, 6, 7, 8})
            Assert.Throws(Of IOException)(Function() ring.Read())
            Assert.False(New RemoteControlRing(ring).Load(RemoteControlTestKit.Now0))
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_TheLog_IsBounded_KeepsOneRotatedCopy_AndTheTailReadsBoth()
        Dim folder As String = Tmp()
        Try
            Dim log As New ExchangeCommandLogFile(folder, ExchangeCommandLogFile.MinMaxBytes)
            For i As Integer = 1 To 5
                log.Append("line-0" & i.ToString(Globalization.CultureInfo.InvariantCulture) & " aaaaaaaaaaaaaaaaaaaaaaaaaaaa")
            Next
            Assert.Equal(2, Directory.GetFiles(folder).Length)
            Assert.True(File.Exists(log.FilePath))
            Assert.True(File.Exists(log.RotatedFilePath))
            Assert.True(New FileInfo(log.FilePath).Length <= ExchangeCommandLogFile.MinMaxBytes)
            Dim tail As IReadOnlyList(Of String) = log.Tail(10)
            Assert.Equal(2, tail.Count)
            Assert.StartsWith("line-04", tail(0))
            Assert.StartsWith("line-05", tail(1))
            Assert.Equal(1, log.Tail(1).Count)
            Assert.StartsWith("line-05", log.Tail(1)(0))

            ' a roomy bound keeps everything in one file, in order
            Dim roomy As String = Tmp()
            Try
                Dim all As New ExchangeCommandLogFile(roomy)
                all.Append("one")
                all.Append("two" & vbCr & vbLf & "forged")      ' a line cannot forge a second line
                all.Append("three")
                Assert.Equal(New String() {"one", "two  forged", "three"}, all.Tail(10).ToArray())
                Assert.False(File.Exists(all.RotatedFilePath))
            Finally
                Wipe(roomy)
            End Try
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_AtomicWrite_ReplacesTheFileWhole_AndLeavesNoTemporaryFile()
        Dim folder As String = Tmp()
        Try
            ExchangeCommandFiles.WriteAtomic(folder, "x.bin", New Byte() {1, 2, 3})
            ExchangeCommandFiles.WriteAtomic(folder, "x.bin", New Byte() {9})
            Assert.Equal(New Byte() {9}, File.ReadAllBytes(Path.Combine(folder, "x.bin")))
            Assert.Single(Directory.GetFiles(folder))
            Assert.Null(ExchangeCommandFiles.ReadBounded(Path.Combine(folder, "absent.bin"), 10))
            Assert.Throws(Of IOException)(Function() ExchangeCommandFiles.ReadBounded(Path.Combine(folder, "x.bin"), 0))
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_WriteAtomic_RetriesTransientLock_AndLeavesNoTemporaryFile()
        Dim folder As String = Tmp()
        Try
            ExchangeCommandFiles.WriteAtomic(folder, "x.bin", New Byte() {1, 2, 3})
            Dim target As String = Path.Combine(folder, "x.bin")
            Dim locked As New System.Threading.ManualResetEventSlim(False)
            Dim startedWrite As New System.Threading.ManualResetEventSlim(False)
            Dim holder As New System.Threading.Thread(
                Sub()
                    Using fs As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                        locked.Set()
                        startedWrite.Wait(5000)
                        System.Threading.Thread.Sleep(120)
                    End Using
                End Sub) With {.IsBackground = True}
            holder.Start()
            Assert.True(locked.Wait(10000))
            startedWrite.Set()
            ExchangeCommandFiles.WriteAtomic(folder, "x.bin", New Byte() {4, 5})
            Assert.True(holder.Join(5000))
            Assert.Equal(New Byte() {4, 5}, File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_WriteAtomic_OnPersistentLock_KeepsOldFile_PropagatesError_AndLeaksNoTemp()
        Dim folder As String = Tmp()
        Try
            Dim original As Byte() = New Byte() {10, 20, 30}
            ExchangeCommandFiles.WriteAtomic(folder, "x.bin", original)
            Dim target As String = Path.Combine(folder, "x.bin")
            Using holder As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim ex As Exception = Xunit.Record.Exception(Sub() ExchangeCommandFiles.WriteAtomic(folder, "x.bin", New Byte() {99}))
                Assert.True(TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException, If(ex Is Nothing, "Expected lock failure", ex.GetType().FullName))
            End Using
            Assert.Equal(original, File.ReadAllBytes(target))
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Wipe(folder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_Settings_PreChangeFixture_ReadsAndWritesByteIdentically()
        Dim folder As String = Tmp()
        Dim secondFolder As String = Tmp()
        Try
            Dim store As New ExchangeCommandSettingsStore(folder)
            store.Save(RemoteControlTestKit.Ticked())
            Dim fixtureBytes As Byte() = File.ReadAllBytes(store.FilePath)

            Dim loaded As RemoteControlSettings = store.Load()
            Assert.False(loaded.ListeningOn)
            Dim second As New ExchangeCommandSettingsStore(secondFolder)
            second.Save(loaded)
            Assert.Equal(fixtureBytes, File.ReadAllBytes(second.FilePath))
            Assert.Empty(Directory.GetFiles(secondFolder, "*.tmp"))
        Finally
            Wipe(folder)
            Wipe(secondFolder)
        End Try
    End Sub

    <Fact>
    Public Sub Storage_Ring_OnPersistentLock_KeepsOldFile_PropagatesError_AndLeaksNoTemp()
        Dim folder As String = Tmp()
        Try
            Dim ring As New ExchangeCommandRingFile(folder)
            ring.Write("{""first"":1}")
            Dim original As Byte() = File.ReadAllBytes(ring.FilePath)
            Using holder As New FileStream(ring.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim ex As Exception = Xunit.Record.Exception(Sub() ring.Write("{""second"":2}"))
                Assert.True(TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException, If(ex Is Nothing, "Expected lock failure", ex.GetType().FullName))
            End Using
            Assert.Equal(original, File.ReadAllBytes(ring.FilePath))
            Assert.Equal("{""first"":1}", ring.Read())
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"))
        Finally
            Wipe(folder)
        End Try
    End Sub

    Private NotInheritable Class PreValidatingConsentAwareRunner
        Implements IRemoteControlVerbRunner, IRemoteControlPreValidator, IRemoteControlConsentAwareRunner

        Public PreValidateCalls As Integer
        Public RefusePre As Boolean
        Public ReadOnly ConsentsSeen As New List(Of RemoteControlConsentOutcome)()
        Public ReadOnly VerbsSeen As New List(Of String)()

        Public Function ValidateBeforeConsent(verb As String, argsJson As String) As RemoteControlAnswer Implements IRemoteControlPreValidator.ValidateBeforeConsent
            PreValidateCalls += 1
            If RefusePre Then
                Return RemoteControlAnswer.Create(RemoteControlStatus.Refused, 10, "bad-argument", "Blocked before prompt.", Nothing)
            End If
            Return Nothing
        End Function

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Return RunWithConsentAsync(verb, argsJson, controller, RemoteControlConsentOutcome.Allow, ct, stillPermitted)
        End Function

        Public Function RunWithConsentAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef,
                                            consent As RemoteControlConsentOutcome, ct As CancellationToken,
                                            Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlConsentAwareRunner.RunWithConsentAsync
            VerbsSeen.Add(verb)
            ConsentsSeen.Add(consent)
            Return Task.FromResult(RemoteControlAnswer.Done("{""consent"":" & CInt(consent).ToString(Globalization.CultureInfo.InvariantCulture) & "}"))
        End Function
    End Class

    Private NotInheritable Class OutcomePromptStub
        Implements IRemoteControlConsentPrompt, IRemoteControlConsentOutcomePrompt

        Public Outcome As RemoteControlConsentOutcome = RemoteControlConsentOutcome.Allow
        Public Calls As Integer

        Public Async Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Return (Await AskOutcomeAsync(request, ct)) <> RemoteControlConsentOutcome.Declined
        End Function

        Public Function AskOutcomeAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of RemoteControlConsentOutcome) Implements IRemoteControlConsentOutcomePrompt.AskOutcomeAsync
            Calls += 1
            Return Task.FromResult(Outcome)
        End Function
    End Class

    <Fact>
    Public Async Function PreValidator_RefusesBeforeConsentPromptOpens_AndRecordsInRing() As Task
        Using rig As New CommandRig()
            Dim runner As New PreValidatingConsentAwareRunner() With {.RefusePre = True}
            rig.Ports.Runner = runner
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            Dim frame As ExchangeEnvelope = rig.Frame(Json("conformance confirm"), "req-pre-1")
            Await rig.SendAsync(frame)
            Await rig.SendAsync(frame)

            Assert.Empty(rig.Prompt.Asked)
            Assert.Empty(runner.VerbsSeen)
            Assert.Equal(1, runner.PreValidateCalls)
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-pre-1")
            Assert.Equal(RemoteControlStatus.Refused, answer.Status)
            Assert.Equal(10, answer.ExitCode)
            Assert.Equal("bad-argument", answer.Reason)
            Assert.Equal("Blocked before prompt.", answer.Message)
        End Using
    End Function

    <Fact>
    Public Async Function ConsentOutcomePrompt_PassesAllowAndPublishToConsentAwareRunner() As Task
        Using rig As New CommandRig()
            Dim runner As New PreValidatingConsentAwareRunner()
            Dim prompt As New OutcomePromptStub() With {.Outcome = RemoteControlConsentOutcome.AllowAndPublish}
            rig.Ports.Runner = runner
            rig.Ports.Prompt = prompt
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            Await rig.SendAsync(rig.Frame(Json("conformance confirm"), "req-outcome-1"))

            Assert.Equal(1, prompt.Calls)
            Assert.Equal(New String() {"conformance confirm"}, runner.VerbsSeen.ToArray())
            Assert.Equal(New RemoteControlConsentOutcome() {RemoteControlConsentOutcome.AllowAndPublish}, runner.ConsentsSeen.ToArray())
            Dim answer As RemoteControlAnswer = rig.AnswerOf("req-outcome-1")
            Assert.Equal(RemoteControlStatus.Done, answer.Status)
            Assert.Contains("""consent"":2", answer.DataJson)
        End Using
    End Function

    <Fact>
    Public Sub R23_NewDevicesTemplate_InheritsFirstSeenOnly_BlocksRevokedAndKeyChanged_AndIsolatesCarriers()
        Dim cat As RemoteControlVerbInfo() = {
            New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"lang"}),
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device, Nothing),
            New RemoteControlVerbInfo("device lock", RemoteControlRisk.DevicePower, RemoteControlConfirm.Grant, Nothing)}
        Dim entryA As String = "entry-a"
        Dim entryB As String = "entry-b"
        Dim tpl As RemoteControlGrant = RemoteControlGrant.EmptyController(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, cat) _
            .WithAllLevels(RemoteControlGrantLevel.Always, cat)

        ' Default template is empty -> newly joining device gets no access.
        Dim fresh As RemoteControlSettings = RemoteControlSettings.Off.WithListening(True)
        Dim inheritedNone As IReadOnlyList(Of RemoteControlGrant) = Nothing
        Dim seenDefault As RemoteControlSettings = fresh.Reconcile(
            entryA, {New RemoteControlDirectoryDevice("dev-old", "k-old", True, "Old")}, cat, "self", inheritedNone, allowInheritance:=True)
        Assert.Empty(inheritedNone)
        Assert.Null(seenDefault.Controller(entryA, "dev-old"))

        ' Configure template on entryA only -> already-known dev-old stays empty; first-seen dev-new inherits with confirm: device clamped to ask.
        Dim armed As RemoteControlSettings = seenDefault.WithNewDeviceTemplate(entryA, tpl)
        Dim inherited As IReadOnlyList(Of RemoteControlGrant) = Nothing
        Dim afterJoin As RemoteControlSettings = armed.Reconcile(
            entryA,
            {New RemoteControlDirectoryDevice("dev-old", "k-old", True, "Old"),
             New RemoteControlDirectoryDevice("dev-new", "k-new", True, "New")},
            cat, "self", inherited, allowInheritance:=True)
        Assert.Single(inherited)
        Assert.Equal("dev-new", inherited(0).DeviceId)
        Assert.Null(afterJoin.Controller(entryA, "dev-old"))
        Assert.Equal(RemoteControlGrantLevel.Ask, afterJoin.Controller(entryA, "dev-new").LevelFor(cat(2), cat))
        Assert.Equal(RemoteControlGrantLevel.Always, afterJoin.Controller(entryA, "dev-new").LevelFor(cat(3), cat))
        Assert.Null(afterJoin.NewDeviceTemplate(entryB))

        ' Serialize/parse roundtrip preserves template, knownDevices, and blockedDevices across restart.
        Dim afterRevoke As RemoteControlSettings = afterJoin.Reconcile(
            entryA, {New RemoteControlDirectoryDevice("dev-old", "k-old", True, "Old")}, cat, "self", inherited, allowInheritance:=True)
        Assert.Null(afterRevoke.Controller(entryA, "dev-new"))
        Assert.Contains("dev-new", afterRevoke.BlockedDevices(entryA))
        Dim persisted As RemoteControlSettings = RemoteControlSettingsJson.Parse(RemoteControlSettingsJson.Serialize(afterRevoke)).WithListening(True)
        Assert.Contains("dev-new", persisted.BlockedDevices(entryA))
        Assert.NotNull(persisted.NewDeviceTemplate(entryA))

        ' Revoked device reappearing (even with a fresh key) never auto-inherits.
        Dim afterReappear As RemoteControlSettings = persisted.Reconcile(
            entryA,
            {New RemoteControlDirectoryDevice("dev-old", "k-old", True, "Old"),
             New RemoteControlDirectoryDevice("dev-new", "k-new-2", True, "New")},
            cat, "self", inherited, allowInheritance:=True)
        Assert.Empty(inherited)
        Assert.Null(afterReappear.Controller(entryA, "dev-new"))

        ' Upgrading catalogue adds new safe verb as always (since all safe were always) and non-safe as no-access.
        Dim expandedCat As RemoteControlVerbInfo() = cat.Concat({
            New RemoteControlVerbInfo("show", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("device exec", RemoteControlRisk.RunsCode, RemoteControlConfirm.Grant, Nothing)}).ToArray()
        Dim migrated As RemoteControlSettings = afterReappear.MigrateForCatalogue(expandedCat)
        Assert.Equal(RemoteControlGrantLevel.Always, migrated.NewDeviceTemplate(entryA).LevelFor(expandedCat(4), expandedCat))
        Assert.Equal(RemoteControlGrantLevel.NoAccess, migrated.NewDeviceTemplate(entryA).LevelFor(expandedCat(5), expandedCat))

        ' WithoutEntry drops only that carrier; WithoutAllNewDeviceTemplates clears templates only.
        Dim withB As RemoteControlSettings = migrated.WithNewDeviceTemplate(entryB, tpl)
        Dim droppedA As RemoteControlSettings = withB.WithoutEntry(entryA)
        Assert.Null(droppedA.NewDeviceTemplate(entryA))
        Assert.NotNull(droppedA.NewDeviceTemplate(entryB))
        Assert.Null(droppedA.WithoutAllNewDeviceTemplates().NewDeviceTemplate(entryB))
    End Sub

    <Fact>
    Public Sub R23_ExchangeCommandTarget_LogsAndNotifiesOnInheritedNewDevice()
        Using rig As New CommandRig()
            Dim cat As RemoteControlVerbCatalogue = DirectCast(rig.Ports.Catalogue, RemoteControlVerbCatalogue)
            Dim verbs As IReadOnlyList(Of RemoteControlVerbInfo) = cat.Verbs()
            Dim notified As New List(Of RemoteControlGrant)()
            rig.Ports.OnInheritedDevices = Sub(grants) notified.AddRange(grants)
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            Dim tpl As RemoteControlGrant = RemoteControlGrant.EmptyController(RemoteControlSettings.NewDeviceTemplateDeviceId, String.Empty, String.Empty, verbs) _
                .WithClassLevel(RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, verbs)
            Assert.True(rig.Target.UpdateSettings(Function(s) s.WithNewDeviceTemplate(RemoteControlTestKit.KitEntryId, tpl)))

            Dim fakeChannel As New InheritDirectoryChannel(rig.Channel, {
                New RemoteControlDirectoryDevice("dev-join", "kem-join", True, "Laptop")})
            Assert.True(rig.Target.OnDirectoryChanged(fakeChannel))
            Assert.Single(notified)
            Assert.Equal("dev-join", notified(0).DeviceId)
            Assert.Contains(rig.LogLines(), Function(l) l.Contains("verb=new-devices") AndAlso l.Contains("dev-join"))
        End Using
    End Sub

    Private NotInheritable Class InheritDirectoryChannel
        Implements IExchangeCommandChannel

        Private ReadOnly _inner As IExchangeCommandChannel
        Private ReadOnly _devices As IReadOnlyList(Of RemoteControlDirectoryDevice)

        Public Sub New(inner As IExchangeCommandChannel, devices As IEnumerable(Of RemoteControlDirectoryDevice))
            _inner = inner
            _devices = New List(Of RemoteControlDirectoryDevice)(devices).AsReadOnly()
        End Sub

        Public ReadOnly Property OwnDeviceId As String Implements IExchangeCommandChannel.OwnDeviceId
            Get
                Return _inner.OwnDeviceId
            End Get
        End Property

        Public Function TrustedKeyOf(deviceId As String) As String Implements IExchangeCommandChannel.TrustedKeyOf
            Return _inner.TrustedKeyOf(deviceId)
        End Function

        Public Function LoadOwnKey() As ExchangeDeviceKey Implements IExchangeCommandChannel.LoadOwnKey
            Return _inner.LoadOwnKey()
        End Function

        Public Function SendAsync(env As ExchangeEnvelope, ct As CancellationToken) As Task(Of Boolean) Implements IExchangeCommandChannel.SendAsync
            Return _inner.SendAsync(env, ct)
        End Function

        Public Function DirectoryDevices() As IReadOnlyList(Of RemoteControlDirectoryDevice) Implements IExchangeCommandChannel.DirectoryDevices
            Return _devices
        End Function
    End Class

    Private NotInheritable Class AccessRecordingCommandsRunner
        Implements IRemoteControlVerbRunner, IRemoteControlCommandsWithAccess

        Public ReadOnly AccessByVerb As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Return Task.FromResult(RemoteControlAnswer.Done("{""ran"":true}"))
        End Function

        Public Function RunCommandsAsync(argsJson As String, controller As RemoteControlControllerRef, accessOf As Func(Of String, String), ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlCommandsWithAccess.RunCommandsAsync
            For Each v As String In {"status", "conformance read", "conformance confirm", "device exec", "nonexistent"}
                AccessByVerb(v) = accessOf.Invoke(v)
            Next
            Return Task.FromResult(RemoteControlAnswer.Done("{""access"":""" & AccessByVerb("device exec") & """}"))
        End Function
    End Class

    <Fact>
    Public Async Function PersonalMode_VerifiedMember_RunsAllClassesWithoutPrompt_ReportsAlways_WritesAuditLog_AndRestoresStrict() As Task
        Using rig As New CommandRig(tick:=True, switchOn:=False)
            Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            Dim verified As Boolean = True
            Dim commandsRunner As New AccessRecordingCommandsRunner()
            Dim catWithCommands As New RemoteControlVerbCatalogue(
                DirectCast(rig.Ports.Catalogue, RemoteControlVerbCatalogue).Verbs().Concat(
                    {New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"lang"})}))
            rig.Ports.Catalogue = catWithCommands
            rig.Ports.Runner = commandsRunner
            rig.Ports.AccessMode = modeStore
            rig.Ports.IsPersonalCircleMember = Function(devId) verified AndAlso String.Equals(devId, CommandRig.ControllerId, StringComparison.Ordinal)
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            ' confirm: device runs without prompting even while strict switch is OFF
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("conformance confirm"), "req-pc-confirm"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-pc-confirm").Status)
            Assert.Empty(rig.Prompt.Asked)

            ' device exec (runs-code) runs without prompting (owner Q1)
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("device exec", "{""command"":""echo hi"",""timeout"":5}"), "req-pc-exec"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-pc-exec").Status)
            Assert.Empty(rig.Prompt.Asked)

            ' commands reports remote.access = always for every catalogue verb, no-access for unknown
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("commands"), "req-pc-cmds"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-pc-cmds").Status)
            Assert.Equal("always", commandsRunner.AccessByVerb("status"))
            Assert.Equal("always", commandsRunner.AccessByVerb("conformance read"))
            Assert.Equal("always", commandsRunner.AccessByVerb("conformance confirm"))
            Assert.Equal("always", commandsRunner.AccessByVerb("device exec"))
            Assert.Equal("no-access", commandsRunner.AccessByVerb("nonexistent"))

            ' P16: target audit log recorded every personal-mode request
            Dim logText As String = String.Join(vbLf, rig.LogLines())
            Assert.Contains("verb=conformance confirm", logText)
            Assert.Contains("verb=device exec", logText)

            ' Unlinked / rogue peer in personal mode is refused not-permitted
            verified = False
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("device exec", "{""command"":""echo no"",""timeout"":5}"), "req-pc-rogue"))
            Assert.Equal(RemoteControlStatus.Refused, rig.AnswerOf("req-pc-rogue").Status)
            Assert.Equal("not-permitted", rig.AnswerOf("req-pc-rogue").Reason)

            ' Switching personal -> strict restores preserved grants and strict switch enforcement immediately
            verified = True
            modeStore.SetForTest(RemoteControlAccessMode.Strict)
            rig.CommandSwitch.SetForTest(True)
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("status"), "req-strict-ok"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-strict-ok").Status)
            Await rig.SendAsync(rig.Frame(RemoteControlTestKit.Json("conformance read"), "req-strict-deny"))
            Assert.Equal("not-permitted", rig.AnswerOf("req-strict-deny").Reason)
            Assert.Contains("verb=conformance read", String.Join(vbLf, rig.LogLines()))
        End Using
    End Function

    ''' <summary>FMSWIN-1374: a package host listens for its Personal circle with its own strict switch off.</summary>
    <Fact>
    Public Async Function PersonalMode_HostStrictSwitchOff_RefusesAnUnlinkedPeerWithAGrant_AndServesTheMember() As Task
        Using rig As New CommandRig(tick:=True, switchOn:=True)
            Dim strictOn As Boolean = False
            Dim verified As Boolean = False
            Dim commandsRunner As New AccessRecordingCommandsRunner()
            rig.Ports.Catalogue = New RemoteControlVerbCatalogue(
                DirectCast(rig.Ports.Catalogue, RemoteControlVerbCatalogue).Verbs().Concat(
                    {New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"lang"})}))
            rig.Ports.Runner = commandsRunner
            rig.Ports.Switch = New ExchangeStrictCommandSwitch(rig.CommandSwitch, Function() strictOn)
            rig.Ports.AccessMode = New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            rig.Ports.IsPersonalCircleMember = Function(devId) verified
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            For Each verb As String In {"commands", "conformance confirm", "status"}
                Dim reqId As String = "req-off-" & verb.Replace(" "c, "-"c)
                Await rig.SendAsync(rig.Frame(Json(verb), reqId))
                Dim refused As RemoteControlAnswer = rig.AnswerOf(reqId)
                Assert.Equal("not-permitted", refused.Reason)
                Assert.Equal(12, refused.ExitCode)
            Next
            Assert.Empty(commandsRunner.AccessByVerb)
            Assert.Empty(rig.Prompt.Asked)
            Assert.Equal(0, rig.Ring.Count)

            verified = True
            Await rig.SendAsync(rig.Frame(Json("commands"), "req-member"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-member").Status)
            Assert.Equal("always", commandsRunner.AccessByVerb("status"))

            ' the host's switch is read live
            verified = False
            strictOn = True
            Await rig.SendAsync(rig.Frame(Json("status"), "req-on"))
            Assert.Equal(RemoteControlStatus.Done, rig.AnswerOf("req-on").Status)
        End Using
    End Function

End Class
#End If
