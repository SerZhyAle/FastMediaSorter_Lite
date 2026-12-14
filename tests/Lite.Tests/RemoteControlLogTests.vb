#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports Xunit

''' <summary>FMSWIN-0373 P3: the log line of REMOTE-CONTROL 0.6 rule 11 (names of options, a count of values, never a
''' value - the one exception being 0.12 rule 27's whole `device exec` command text, FMSWIN-0630) and the
''' stored settings of rules 8 to 10 (the switch is off by default, a damaged store reads as off).</summary>
Public Class RemoteControlLogTests

    Private Const SecretOne As String = "SECRETVALUE-1"
    Private Const SecretTwo As String = "TOPSECRET\\share\\payroll.xlsx"

    Private Shared Function LineFor(args As String, Optional verb As String = "go") As String
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json(verb, args))
        Assert.True(parsed.IsOk)
        Dim info As RemoteControlVerbInfo = RemoteControlTestKit.Catalogue().TryGet(verb)
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.Done()
        Dim entry As RemoteControlLogEntry = RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, RemoteControlTestKit.ControllerName, RemoteControlTestKit.ControllerId, parsed.Request, info, answer)
        Return RemoteControlLogWriter.Describe(entry)
    End Function

    <Fact>
    Public Sub TheLine_NamesTheOptionsAndCountsTheValues_NeverPrintingAValue()
        Dim line As String = LineFor("{""target"":""" & SecretOne & """,""mode"":""" & SecretTwo & """,""path"":""C:\\private\\diary.txt""}")
        Assert.DoesNotContain("SECRETVALUE", line)
        Assert.DoesNotContain("TOPSECRET", line)
        Assert.DoesNotContain("payroll", line)
        Assert.DoesNotContain("diary", line)
        Assert.DoesNotContain("private", line)
        Assert.Contains("args=target,mode", line)
        Assert.Contains("unknownArgs=1", line)
        Assert.Contains("values=3 redacted", line)
        Assert.Contains("verb=go", line)
        Assert.Contains("class=safe", line)
        Assert.Contains("outcome=done", line)
        Assert.Contains("exit=0", line)
        Assert.Equal("2026-11-20T12:00:00Z | controller=Phone of the person (dev-ctl-1) | verb=go | class=safe | outcome=done | exit=0 | args=target,mode | unknownArgs=1 | values=3 redacted", line)
    End Sub

    <Fact>
    Public Sub AnOptionNameTheVerbDoesNotHave_IsCountedAndNeverPrinted_BecauseTheControllerChoseThatText()
        Dim line As String = LineFor("{""FORGED-NAME-WITH-A-SECRET"":1}")
        Assert.DoesNotContain("FORGED", line)
        Assert.Contains("args=-", line)
        Assert.Contains("unknownArgs=1", line)
        Assert.Contains("values=1 redacted", line)
    End Sub

    <Fact>
    Public Sub ARequestWithoutOptions_LogsAnEmptyNameListAndZeroValues()
        Dim line As String = LineFor("{}", "status")
        Assert.Contains("args=- | unknownArgs=0 | values=0 redacted", line)
    End Sub

    ''' <summary>0.12 rule 27 (FMSWIN-0630): `device exec`'s `--command` is the one value the line keeps whole - the audit
    ''' trail a person reads to know what ran on their machine. The values count still says redacted, and the command text
    ''' is the last member of the line.</summary>
    <Fact>
    Public Sub ADeviceExecRequest_LogsTheWholeCommandText_TheOneUnredactedValue()
        Dim line As String = LineFor("{""command"":""dir | findstr x"",""timeout"":60}", "device exec")
        Assert.Contains("args=command,timeout", line)
        Assert.Contains("unknownArgs=0", line)
        Assert.Contains("values=2 redacted", line)
        Assert.Contains("command=dir | findstr x", line)
        Assert.Contains("verb=device exec", line)
    End Sub

    ''' <summary>The one unredacted value still cannot forge a line: control characters are replaced (a multi-line value
    ''' cannot add a second line), and no other verb's line carries a command member at all.</summary>
    <Fact>
    Public Sub TheWholeCommandText_CannotForgeALine_AndOnlyDeviceExecCarriesOne()
        Dim line As String = LineFor("{""command"":""echo a\r\nforged""}", "device exec")
        Assert.DoesNotContain(vbCr, line)
        Assert.DoesNotContain(vbLf, line)
        Assert.Contains("command=echo a__forged", line)
        Dim plain As String = LineFor("{}", "status")
        Assert.DoesNotContain("command=", plain)
    End Sub

    <Fact>
    Public Sub ARefusedRequest_LogsTheStatusReasonAndExit()
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json("conformance read"))
        Dim answer As RemoteControlAnswer = RemoteControlAnswer.FromRefusal(RemoteControlRefusal.NotPermitted)
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, RemoteControlTestKit.ControllerName, RemoteControlTestKit.ControllerId,
            parsed.Request, RemoteControlTestKit.Catalogue().TryGet("conformance read"), answer))
        Assert.Contains("class=reads-user-data", line)
        Assert.Contains("outcome=refused/not-permitted", line)
        Assert.Contains("exit=12", line)
    End Sub

    <Fact>
    Public Sub AVerbThatIsNotARemoteVerb_LogsNoClass_AndTheVerbTextIsCleaned()
        ' the parser already refuses a verb with a control character; the writer must hold on its own all the same
        Assert.Same(RemoteControlRefusal.BadArgument, RemoteControlRequestParser.Parse(RemoteControlTestKit.Json("evil\r\nstatus")).Refusal)
        Dim hostile As New RemoteControlRequest("evil" & vbCrLf & "2026-11-20T12:00:00Z | controller=trusted | verb=status", RemoteControlTestKit.Now0, 120, Nothing)
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, RemoteControlTestKit.ControllerName, RemoteControlTestKit.ControllerId,
            hostile, Nothing, RemoteControlAnswer.FromRefusal(RemoteControlRefusal.UnknownVerb)))
        Assert.DoesNotContain(vbCr, line)
        Assert.DoesNotContain(vbLf, line)
        Assert.Contains("class=-", line)
        Assert.Contains("outcome=refused/unknown-verb", line)
        Assert.Equal(8, line.Split(New String() {" | "}, StringSplitOptions.None).Length - 1)
    End Sub

    <Fact>
    Public Sub ADeviceNameWithLineBreaksAndSeparators_CannotForgeALine()
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json("status"))
        Dim hostile As String = "Phone" & vbCrLf & "2026-11-20T12:00:00Z | controller=Admin (x) | verb=status | outcome=done"
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, hostile, "dev|1" & vbLf & "x",
            parsed.Request, RemoteControlTestKit.Catalogue().TryGet("status"), RemoteControlAnswer.Done()))
        Assert.DoesNotContain(vbCr, line)
        Assert.DoesNotContain(vbLf, line)
        Assert.Equal(8, line.Split(New String() {" | "}, StringSplitOptions.None).Length - 1)
        Assert.Contains("controller=Phone", line)
    End Sub

    <Fact>
    Public Sub EveryFieldIsCutToSixtyFourCharacters()
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json("status"))
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(RemoteControlTestKit.Now0, New String("N"c, 500), New String("D"c, 500),
            parsed.Request, RemoteControlTestKit.Catalogue().TryGet("status"), RemoteControlAnswer.Done()))
        Assert.True(line.Length < 400)
        Assert.Contains(New String("N"c, 64) & " (" & New String("D"c, 64) & ")", line)
        Assert.DoesNotContain(New String("N"c, 65), line)
    End Sub

    <Fact>
    Public Sub ABoxThatDidNotOpen_IsLoggedAsSealedFailed_WithTheClearSenderMarkedUnverified()
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0, "dev-from-the-frame"))
        Assert.Contains("controller=unverified (dev-from-the-frame)", line)
        Assert.Contains("outcome=sealed-failed", line)
        Assert.Contains("exit=-", line)
        Assert.Contains("verb=-", line)
    End Sub

    <Fact>
    Public Sub TheSinkIsBounded_AndDropsTheOldestLines()
        Dim sink As New MemoryRemoteControlLogSink(3)
        For index As Integer = 1 To 5
            RemoteControlLogWriter.Write(sink, RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0.AddSeconds(index), "dev-" & index.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        Next
        Assert.Equal(3, sink.Count)
        Dim tail As IReadOnlyList(Of String) = sink.Tail(10)
        Assert.Equal(3, tail.Count)
        Assert.Contains("dev-3", tail(0))
        Assert.Contains("dev-5", tail(2))
        Assert.Equal(1, sink.Tail(1).Count)
        Assert.Contains("dev-5", sink.Tail(1)(0))
        Assert.Equal(0, sink.Tail(0).Count)
        RemoteControlLogWriter.Write(Nothing, RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0, "dev-x"))
    End Sub

    ' ---- the stored settings (rules 8 to 10) ----

    <Fact>
    Public Sub TheSwitchIsOffByDefault_WithNoController()
        Dim off As RemoteControlSettings = RemoteControlSettings.Off
        Assert.False(off.ListeningOn)
        Assert.Empty(off.EntryIds)
        Assert.False(New MemoryRemoteControlStore().Load().ListeningOn)
        Assert.False(RemoteControlSettingsJson.Parse(Nothing).ListeningOn)
        Assert.False(RemoteControlSettingsJson.Parse(String.Empty).ListeningOn)
    End Sub

    <Fact>
    Public Sub ANewlyTickedController_HasOnlySafeWithConsentAlways()
        Dim settings As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim grant As RemoteControlGrant = settings.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId)
        Assert.NotNull(grant)
        Assert.True(grant.IsGranted(RemoteControlRisk.Safe))
        Assert.Equal(RemoteControlConsent.Always, grant.ConsentFor(RemoteControlRisk.Safe))
        Assert.False(grant.IsGranted(RemoteControlRisk.ReadsUserData))
        Assert.False(grant.IsGranted(RemoteControlRisk.WritesUserData))
        Assert.False(grant.IsGranted(RemoteControlRisk.LeavesMachine))
        Assert.False(grant.IsGranted(RemoteControlRisk.RunsCode))
        Assert.Equal(RemoteControlConsent.Ask, RemoteControlRisks.DefaultConsent(RemoteControlRisk.ReadsUserData))
        Assert.Equal(RemoteControlConsent.Ask, RemoteControlRisks.DefaultConsent(RemoteControlRisk.LeavesMachine))
        Assert.Equal(RemoteControlConsent.Ask, RemoteControlRisks.DefaultConsent(RemoteControlRisk.RunsCode))
    End Sub

    <Fact>
    Public Sub TheSettingsRoundTripThroughTheStore_WithEveryClassAndConsent()
        Dim store As New MemoryRemoteControlStore()
        Dim grant As RemoteControlGrant = RemoteControlGrant.NewController("dev-2", "key-2", "Laptop") _
            .WithClass(RemoteControlRisk.ReadsUserData, RemoteControlConsent.Ask) _
            .WithClass(RemoteControlRisk.WritesUserData, RemoteControlConsent.Always)
        store.Save(RemoteControlTestKit.Ticked().WithController("entry-2", grant))
        Assert.Equal(1, store.SaveCount)

        Dim loaded As RemoteControlSettings = store.Load()
        Assert.True(loaded.ListeningOn)
        Assert.Equal(2, loaded.EntryIds.Count)
        Dim again As RemoteControlGrant = loaded.Controller("entry-2", "dev-2")
        Assert.Equal("key-2", again.KeyId)
        Assert.Equal("Laptop", again.DeviceName)
        Assert.Equal(RemoteControlConsent.Ask, again.ConsentFor(RemoteControlRisk.ReadsUserData))
        Assert.Equal(RemoteControlConsent.Always, again.ConsentFor(RemoteControlRisk.WritesUserData))
        Assert.False(again.IsGranted(RemoteControlRisk.LeavesMachine))
        Assert.NotNull(loaded.Controller(RemoteControlTestKit.KitEntryId, RemoteControlTestKit.ControllerId))
        Assert.Equal(store.StoredText, RemoteControlSettingsJson.Serialize(loaded))
    End Sub

    <Theory>
    <InlineData("not json")>
    <InlineData("[]")>
    <InlineData("{}")>
    <InlineData("{""v"":2,""listening"":true,""entries"":[]}")>
    <InlineData("{""v"":""1"",""listening"":true,""entries"":[]}")>
    <InlineData("{""v"":1,""listening"":""true"",""entries"":[]}")>
    <InlineData("{""v"":1,""listening"":1,""entries"":[]}")>
    <InlineData("{""v"":1,""listening"":tru")>
    Public Sub ADamagedStore_ReadsAsTheSwitchOff_WithNoControllers(text As String)
        Dim settings As RemoteControlSettings = RemoteControlSettingsJson.Parse(text)
        Assert.False(settings.ListeningOn)
        Assert.Empty(settings.EntryIds)
    End Sub

    <Fact>
    Public Sub AnUnknownClassTokenInTheStore_IsDropped_AndAnUnknownConsentReadsAsAsk()
        Dim text As String = "{""v"":1,""listening"":true,""entries"":[{""entry"":""e"",""controllers"":[{""deviceId"":""d"",""keyId"":""k"",""name"":""n"",""classes"":{""safe"":""always"",""root"":""always"",""reads-user-data"":""sometimes"",""leaves-machine"":true}}]}]}"
        Dim grant As RemoteControlGrant = RemoteControlSettingsJson.Parse(text).Controller("e", "d")
        Assert.NotNull(grant)
        Assert.Equal(RemoteControlConsent.Always, grant.ConsentFor(RemoteControlRisk.Safe))
        Assert.True(grant.IsGranted(RemoteControlRisk.ReadsUserData))
        Assert.Equal(RemoteControlConsent.Ask, grant.ConsentFor(RemoteControlRisk.ReadsUserData))
        Assert.Equal(RemoteControlConsent.Ask, grant.ConsentFor(RemoteControlRisk.LeavesMachine))
        Assert.False(grant.IsGranted(RemoteControlRisk.WritesUserData))
    End Sub

    <Fact>
    Public Sub AControllerWithoutADeviceIdOrKey_IsNotLoaded()
        Dim text As String = "{""v"":1,""listening"":true,""entries"":[{""entry"":""e"",""controllers"":[{""deviceId"":"""",""keyId"":""k""},{""deviceId"":""d""},{""keyId"":""k""}]}]}"
        Dim settings As RemoteControlSettings = RemoteControlSettingsJson.Parse(text)
        Assert.True(settings.ListeningOn)
        Assert.Empty(settings.Controllers("e"))
    End Sub

    <Fact>
    Public Sub LegacyClassOnlyJson_MigratesLosslessly_ClampsDeviceConfirm_AndWritesLowestClassSummary()
        Dim legacyJson As String = "{""v"":1,""listening"":true,""entries"":[{""entry"":""e"",""controllers"":[{""deviceId"":""d"",""keyId"":""k"",""deviceName"":""Phone"",""classes"":{""safe"":""always"",""writes-user-data"":""ask""}}]}]}"
        Dim parsed As RemoteControlSettings = RemoteControlSettingsJson.Parse(legacyJson)
        Dim catVerbs As RemoteControlVerbInfo() = {
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("go", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("conformance confirm", RemoteControlRisk.Safe, RemoteControlConfirm.Device, Nothing),
            New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device, Nothing),
            New RemoteControlVerbInfo("share list", RemoteControlRisk.ReadsUserData, RemoteControlConfirm.Grant, Nothing)}

        Dim migrated As RemoteControlSettings = parsed.MigrateForCatalogue(catVerbs)
        Dim g As RemoteControlGrant = migrated.Controller("e", "d")
        Assert.NotNull(g)
        Assert.True(g.HasVerbGrants)
        Assert.Equal(RemoteControlGrantLevel.Always, g.LevelFor(catVerbs(0), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.Always, g.LevelFor(catVerbs(1), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.Ask, g.LevelFor(catVerbs(2), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.Ask, g.LevelFor(catVerbs(3), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.NoAccess, g.LevelFor(catVerbs(4), catVerbs))
        Assert.Equal("mixed", g.ClassSummary(RemoteControlRisk.Safe, catVerbs))

        Dim serialized As String = RemoteControlSettingsJson.Serialize(migrated)
        Assert.Contains("""verbs"":{", serialized)
        Assert.Contains("""safe"":""ask""", serialized)
        Dim roundTrip As RemoteControlGrant = RemoteControlSettingsJson.Parse(serialized).Controller("e", "d")
        Assert.Equal(RemoteControlGrantLevel.Always, roundTrip.LevelFor(catVerbs(0), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.Ask, roundTrip.LevelFor(catVerbs(2), catVerbs))
        Assert.Equal(RemoteControlGrantLevel.NoAccess, roundTrip.LevelFor(catVerbs(4), catVerbs))
    End Sub

    <Fact>
    Public Sub NewlyAddedVerb_StartsNoAccessOutsideSafe_AndOnlyAlwaysInSafeWhenAllOtherSafeAlways()
        Dim v1 As RemoteControlVerbInfo() = {
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("go", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Grant, Nothing)}
        Dim allSafeAlways As RemoteControlGrant = RemoteControlGrant.EmptyController("d", "k", "Phone", v1) _
            .WithClassLevel(RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, v1) _
            .WithClassLevel(RemoteControlRisk.WritesUserData, RemoteControlGrantLevel.Always, v1)

        Dim expanded As RemoteControlVerbInfo() = {
            v1(0), v1(1), v1(2),
            New RemoteControlVerbInfo("new safe", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("new write", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Grant, Nothing)}
        Assert.Equal(RemoteControlGrantLevel.Always, allSafeAlways.LevelFor(expanded(3), expanded))
        Assert.Equal(RemoteControlGrantLevel.NoAccess, allSafeAlways.LevelFor(expanded(4), expanded))

        Dim partialSafe As RemoteControlGrant = allSafeAlways.WithVerb(v1(1), RemoteControlGrantLevel.Ask, v1)
        Assert.Equal(RemoteControlGrantLevel.NoAccess, partialSafe.LevelFor(expanded(3), expanded))
    End Sub

    <Fact>
    Public Sub BaseVerbs_MoveTogetherThroughRowBasics()
        Dim verbs As RemoteControlVerbInfo() = {
            New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("version", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("exchange status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("go", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing)}
        Dim updated As RemoteControlGrant = RemoteControlGrant.EmptyController("d", "k", "Phone", verbs) _
            .WithVerb(verbs(3), RemoteControlGrantLevel.Ask, verbs)
        For i As Integer = 0 To 3
            Assert.Equal(RemoteControlGrantLevel.Ask, updated.LevelFor(verbs(i), verbs))
        Next
        Assert.Equal(RemoteControlGrantLevel.NoAccess, updated.LevelFor(verbs(4), verbs))
    End Sub

End Class
#End If
