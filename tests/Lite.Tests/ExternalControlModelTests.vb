#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' FMSWIN-0387 P1: the pure model of the External control window (WINDOW.md sections 4 to 6, REMOTE-CONTROL rule 18). No window, no
''' language and no clock: every word and time is injected, and the T5 lines are the real text <see cref="RemoteControlLogWriter.Describe"/>
''' writes, so a change of the log shape fails here and not on a screen.
''' </summary>
Public Class ExternalControlModelTests

    Private Const Entry1 As String = RemoteControlTestKit.KitEntryId
    Private Const Device1 As String = RemoteControlTestKit.ControllerId
    Private Const Key1 As String = RemoteControlTestKit.ControllerKey

    Private Shared Function Verb(name As String, risk As RemoteControlRisk) As RemoteControlVerbInfo
        Return New RemoteControlVerbInfo(name, risk, RemoteControlConfirm.Grant, Nothing)
    End Function

    ''' <summary>The words a fact injects: the outcome token in capitals, a fixed time text, the verb name in brackets.</summary>
    Private Shared Function FakeWords() As ExternalControlLineWords
        Dim fake As New ExternalControlLineWords()
        fake.OutcomeWord = Function(token) token.ToUpperInvariant()
        fake.VerbSummary = Function(name) "[" & name & "]"
        fake.FormatTime = Function(moment) moment.UtcDateTime.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
        fake.UnknownDevice = "unknown"
        Return fake
    End Function

    Private Shared Function LineOf(request As String, answer As RemoteControlAnswer, Optional at As DateTimeOffset? = Nothing, Optional name As String = RemoteControlTestKit.ControllerName, Optional verb As String = "go") As String
        Dim parsed As RemoteControlParseOutcome = RemoteControlRequestParser.Parse(RemoteControlTestKit.Json(verb, request))
        Assert.True(parsed.IsOk)
        Dim moment As DateTimeOffset = If(at.HasValue, at.Value, RemoteControlTestKit.Now0)
        Return RemoteControlLogWriter.Describe(RemoteControlLogWriter.ForRequest(moment, name, Device1, parsed.Request, RemoteControlTestKit.Catalogue().TryGet(verb), answer))
    End Function

    ' ---- T1 ---------------------------------------------------------------------------------------------------------------

    <Theory>
    <InlineData(False, 0, False, False, ExternalControlState.Off, ExternalControlActionKind.None)>
    <InlineData(False, 3, True, True, ExternalControlState.Off, ExternalControlActionKind.None)>
    <InlineData(True, 0, False, False, ExternalControlState.NoServer, ExternalControlActionKind.OpenExchange)>
    <InlineData(True, 0, True, True, ExternalControlState.NoServer, ExternalControlActionKind.OpenExchange)>
    <InlineData(True, 2, True, True, ExternalControlState.SignIn, ExternalControlActionKind.SignIn)>
    <InlineData(True, 2, True, False, ExternalControlState.SignIn, ExternalControlActionKind.SignIn)>
    <InlineData(True, 2, False, False, ExternalControlState.Offline, ExternalControlActionKind.None)>
    <InlineData(True, 1, False, True, ExternalControlState.Ready, ExternalControlActionKind.None)>
    Public Sub ChooseState_TakesTheFirstStateOfT1ThatHolds(listening As Boolean, entries As Integer, needsSignIn As Boolean, live As Boolean, state As ExternalControlState, action As ExternalControlActionKind)
        Dim choice As ExternalControlStateChoice = ExternalControlModel.ChooseState(listening, entries, needsSignIn, live)
        Assert.Equal(state, choice.State)
        Assert.Equal(action, choice.ActionKind)
        Assert.Equal(ExternalControlKeys.StateKey(state), choice.StateKey)
        Assert.Equal(ExternalControlKeys.ActionKey(action), choice.ActionKey)
        Assert.Contains(choice.StateKey, ExternalControlKeys.TargetKeys)
        If choice.ActionKey IsNot Nothing Then Assert.Contains(choice.ActionKey, ExternalControlKeys.TargetKeys)
    End Sub

    <Theory>
    <InlineData(False, 0, False, False, True, True, ExternalControlState.Off, "state-off", ExternalControlActionKind.None)>
    <InlineData(True, 0, False, False, False, False, ExternalControlState.NoServer, "state-no-channel", ExternalControlActionKind.OpenExchange)>
    <InlineData(True, 0, False, False, True, True, ExternalControlState.Ready, "state-ready", ExternalControlActionKind.None)>
    <InlineData(True, 0, False, False, True, False, ExternalControlState.Offline, "state-offline-channel", ExternalControlActionKind.None)>
    <InlineData(True, 1, True, False, True, True, ExternalControlState.Ready, "state-ready", ExternalControlActionKind.None)>
    <InlineData(True, 1, True, False, True, False, ExternalControlState.SignIn, "state-sign-in", ExternalControlActionKind.SignIn)>
    <InlineData(True, 1, False, True, False, False, ExternalControlState.Ready, "state-ready", ExternalControlActionKind.None)>
    Public Sub ChooseState_WithDriveSupport_TreatsActiveDriveAsReadyAndUsesChannelKeys(listening As Boolean, serverEntries As Integer, serverNeedsSignIn As Boolean, serverLive As Boolean,
                                                                                       driveConfigured As Boolean, driveActive As Boolean, expectedState As ExternalControlState,
                                                                                       expectedKey As String, expectedAction As ExternalControlActionKind)
        Dim choice As ExternalControlStateChoice = ExternalControlModel.ChooseState(
            listening, serverEntries, serverNeedsSignIn, serverLive, driveConfigured, driveActive, supportsDrive:=True)
        Assert.Equal(expectedState, choice.State)
        Assert.Equal(expectedKey, choice.StateKey)
        Assert.Equal(expectedAction, choice.ActionKind)
        Assert.Contains(choice.StateKey, ExternalControlKeys.TargetKeys)
    End Sub

    ''' <summary>FMSWIN-1448: the T1 state follows the access mode - a linked program in personal mode reads as on with the switch off.</summary>
    <Theory>
    <InlineData(False, RemoteControlAccessMode.Strict, False, ExternalControlState.Off)>
    <InlineData(False, RemoteControlAccessMode.Strict, True, ExternalControlState.Off)>
    <InlineData(False, RemoteControlAccessMode.Personal, False, ExternalControlState.Off)>
    <InlineData(False, RemoteControlAccessMode.Personal, True, ExternalControlState.Ready)>
    <InlineData(True, RemoteControlAccessMode.Strict, False, ExternalControlState.Ready)>
    Public Sub ChooseState_FollowsTheAccessMode(switchOn As Boolean, mode As RemoteControlAccessMode, hasCircle As Boolean, expected As ExternalControlState)
        Dim listening As Boolean = ExternalControlModel.EffectiveListening(switchOn, mode, hasCircle)
        Assert.Equal(expected, ExternalControlModel.ChooseState(listening, 1, False, True).State)
    End Sub

    ' ---- T3: class rows -----------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub ClassRows_AreInTheFixedOrder_WhateverTheOrderOfTheVerbs()
        Dim verbs As RemoteControlVerbInfo() = {
            Verb("send", RemoteControlRisk.LeavesMachine), Verb("delete", RemoteControlRisk.WritesUserData),
            Verb("read", RemoteControlRisk.ReadsUserData), Verb("status", RemoteControlRisk.Safe)}
        Dim rows As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows(verbs, Nothing)
        Assert.Equal({RemoteControlRisk.Safe, RemoteControlRisk.ReadsUserData, RemoteControlRisk.WritesUserData, RemoteControlRisk.LeavesMachine}, rows.Select(Function(r) r.Risk).ToArray())
        Assert.Equal({"class-safe", "class-reads-user-data", "class-writes-user-data", "class-leaves-machine"}, rows.Select(Function(r) r.ClassKey).ToArray())
    End Sub

    <Fact>
    Public Sub ClassRows_ShowOnlyTheClassesTheProgramHasVerbsIn_AShippingBuildShowsSafeAlone()
        Dim rows As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows({Verb("status", RemoteControlRisk.Safe), Verb("go", RemoteControlRisk.Safe)}, Nothing)
        Assert.Single(rows)
        Assert.Equal(RemoteControlRisk.Safe, rows(0).Risk)
        Assert.Equal({"status", "go"}, rows(0).VerbNames.ToArray())
        Assert.Empty(ExternalControlModel.ClassRows(Nothing, Nothing))
        Assert.Empty(ExternalControlModel.ClassRows(New RemoteControlVerbInfo() {}, Nothing))
    End Sub

    <Fact>
    Public Sub ClassRows_TakeTheSummariesFromTheCallerAndFallBackToTheVerbName()
        Dim verbs As RemoteControlVerbInfo() = {Verb("status", RemoteControlRisk.Safe), Verb("go", RemoteControlRisk.Safe)}
        Dim withWords As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows(verbs, Function(name) If(name = "go", "", "show status"))
        Assert.Equal({"show status", "go"}, withWords(0).Summaries.ToArray())
        Dim noWords As IReadOnlyList(Of ExternalControlClassRow) = ExternalControlModel.ClassRows(verbs, Nothing)
        Assert.Equal({"status", "go"}, noWords(0).Summaries.ToArray())
    End Sub

    <Fact>
    Public Sub SummaryLine_JoinsTheSummaries_AndCutsALongOneWithTwoDots()
        Dim row As New ExternalControlClassRow(RemoteControlRisk.Safe, {"a", "b", "c"}, {"alpha", "beta", "gamma"})
        Assert.Equal("alpha, beta, gamma", row.SummaryLine(40))
        Assert.Equal("alpha, bet..", row.SummaryLine(12))
        Assert.Equal("alpha, beta, gamma", row.SummaryLine(18))
        Assert.Equal("..", row.SummaryLine(2))
        Assert.Equal(String.Empty, New ExternalControlClassRow(RemoteControlRisk.Safe, Nothing, Nothing).SummaryLine(10))
    End Sub

    <Fact>
    Public Sub CutWithDots_NeverSplitsASurrogatePair_AndNeverUsesAnEllipsisCharacter()
        Dim text As String = "ab" & ChrW(&HD83D) & ChrW(&HDE00) & "cdef"
        Dim cut As String = ExternalControlModel.CutWithDots(text, 5)
        Assert.Equal("ab..", cut)
        Assert.DoesNotContain(ChrW(&H2026).ToString(), cut)
        Assert.Equal("abc", ExternalControlModel.CutWithDots("abc", 3))
        Assert.Equal(String.Empty, ExternalControlModel.CutWithDots(Nothing, 3))
    End Sub

    ' ---- T3: the choice and the grants --------------------------------------------------------------------------------------

    <Fact>
    Public Sub Tick_GivesSafeAlways_AndEveryOtherClassNoAccess()
        Dim settings As RemoteControlSettings = ExternalControlModel.Tick(RemoteControlSettings.Off, Entry1, Device1, Key1, RemoteControlTestKit.ControllerName)
        Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(settings, Entry1, Device1, Key1)
        Assert.NotNull(grant)
        Assert.Equal(ExternalControlChoice.Always, ExternalControlModel.ChoiceOf(grant, RemoteControlRisk.Safe))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(grant, RemoteControlRisk.ReadsUserData))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(grant, RemoteControlRisk.WritesUserData))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(grant, RemoteControlRisk.LeavesMachine))
        Assert.True(ExternalControlModel.HoldsGrants(grant))
    End Sub

    <Fact>
    Public Sub Tick_OfATickedDeviceWithTheSameKey_ChangesNothing_AndAnotherKeyStartsAgainFromTheDefaults()
        Dim ticked As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim widened As RemoteControlSettings = ExternalControlModel.ApplyChoice(ticked, Entry1, Device1, RemoteControlRisk.ReadsUserData, ExternalControlChoice.Ask)
        Dim again As RemoteControlSettings = ExternalControlModel.Tick(widened, Entry1, Device1, Key1, RemoteControlTestKit.ControllerName)
        Assert.Equal(ExternalControlChoice.Ask, ExternalControlModel.ChoiceOf(ExternalControlModel.GrantOf(again, Entry1, Device1, Key1), RemoteControlRisk.ReadsUserData))

        Dim rekeyed As RemoteControlSettings = ExternalControlModel.Tick(widened, Entry1, Device1, "key-2", RemoteControlTestKit.ControllerName)
        Assert.Null(ExternalControlModel.GrantOf(rekeyed, Entry1, Device1, Key1))
        Dim fresh As RemoteControlGrant = ExternalControlModel.GrantOf(rekeyed, Entry1, Device1, "key-2")
        Assert.NotNull(fresh)
        Assert.Equal(ExternalControlChoice.Always, ExternalControlModel.ChoiceOf(fresh, RemoteControlRisk.Safe))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(fresh, RemoteControlRisk.ReadsUserData))
    End Sub

    <Fact>
    Public Sub GrantOf_IsNothingForAnUntickedDevice_AndForAKeyThatIsNotTheTickedOne()
        Dim ticked As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Assert.NotNull(ExternalControlModel.GrantOf(ticked, Entry1, Device1, Key1))
        Assert.Null(ExternalControlModel.GrantOf(ticked, Entry1, Device1, "other-key"))
        Assert.Null(ExternalControlModel.GrantOf(ticked, Entry1, "dev-other", Key1))
        Assert.Null(ExternalControlModel.GrantOf(Nothing, Entry1, Device1, Key1))
        Assert.False(ExternalControlModel.HoldsGrants(Nothing))
    End Sub

    <Fact>
    Public Sub NobodyAllowed_HoldsNoGrants()
        Assert.False(ExternalControlModel.HoldsGrants(ExternalControlModel.GrantOf(RemoteControlSettings.Off, Entry1, Device1, Key1)))
        Dim allDenied As RemoteControlSettings = RemoteControlTestKit.Ticked()
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            allDenied = ExternalControlModel.ApplyChoice(allDenied, Entry1, Device1, risk, ExternalControlChoice.NoAccess)
        Next
        Assert.False(ExternalControlModel.HoldsGrants(ExternalControlModel.GrantOf(allDenied, Entry1, Device1, Key1)))
    End Sub

    <Fact>
    Public Sub Untick_DropsTheDeviceWithAllItsGrants()
        Dim ticked As RemoteControlSettings = ExternalControlModel.ApplyChoice(RemoteControlTestKit.Ticked(), Entry1, Device1, RemoteControlRisk.WritesUserData, ExternalControlChoice.Ask)
        Dim cleared As RemoteControlSettings = ExternalControlModel.Untick(ticked, Entry1, Device1)
        Assert.Null(ExternalControlModel.GrantOf(cleared, Entry1, Device1, Key1))
        Assert.Null(cleared.Controller(Entry1, Device1))
    End Sub

    <Theory>
    <InlineData(ExternalControlChoice.NoAccess)>
    <InlineData(ExternalControlChoice.Ask)>
    <InlineData(ExternalControlChoice.Always)>
    Public Sub TheChoice_RoundTripsThroughTheGrant_ForEveryClass_AndLeavesTheOtherClassesAlone(choice As ExternalControlChoice)
        For Each risk As RemoteControlRisk In RemoteControlRisks.All
            Dim before As RemoteControlGrant = ExternalControlModel.GrantOf(RemoteControlTestKit.Ticked(), Entry1, Device1, Key1)
            Dim after As RemoteControlGrant = ExternalControlModel.WithChoice(before, risk, choice)
            Assert.Equal(choice, ExternalControlModel.ChoiceOf(after, risk))
            For Each other As RemoteControlRisk In RemoteControlRisks.All
                If other = risk Then Continue For
                Assert.Equal(ExternalControlModel.ChoiceOf(before, other), ExternalControlModel.ChoiceOf(after, other))
            Next
        Next
    End Sub

    <Fact>
    Public Sub TheThreeChoices_MapOntoGrantsAndConsent_ByRules9And10()
        Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(RemoteControlTestKit.Ticked(), Entry1, Device1, Key1)
        Dim asked As RemoteControlGrant = ExternalControlModel.WithChoice(grant, RemoteControlRisk.LeavesMachine, ExternalControlChoice.Ask)
        Assert.True(asked.IsGranted(RemoteControlRisk.LeavesMachine))
        Assert.Equal(RemoteControlConsent.Ask, asked.ConsentFor(RemoteControlRisk.LeavesMachine))
        Dim always As RemoteControlGrant = ExternalControlModel.WithChoice(asked, RemoteControlRisk.LeavesMachine, ExternalControlChoice.Always)
        Assert.Equal(RemoteControlConsent.Always, always.ConsentFor(RemoteControlRisk.LeavesMachine))
        Dim none As RemoteControlGrant = ExternalControlModel.WithChoice(always, RemoteControlRisk.LeavesMachine, ExternalControlChoice.NoAccess)
        Assert.False(none.IsGranted(RemoteControlRisk.LeavesMachine))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(Nothing, RemoteControlRisk.Safe))
        Assert.Null(ExternalControlModel.WithChoice(Nothing, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
    End Sub

    <Fact>
    Public Sub ApplyChoice_ChangesOnlyTheNamedDevice_AndIsANoOpForAnUntickedOne()
        Dim two As RemoteControlSettings = ExternalControlModel.Tick(RemoteControlTestKit.Ticked(), Entry1, "dev-ctl-2", "key-2", "Tablet")
        Dim changed As RemoteControlSettings = ExternalControlModel.ApplyChoice(two, Entry1, Device1, RemoteControlRisk.ReadsUserData, ExternalControlChoice.Ask)
        Assert.Equal(ExternalControlChoice.Ask, ExternalControlModel.ChoiceOf(changed.Controller(Entry1, Device1), RemoteControlRisk.ReadsUserData))
        Assert.Equal(ExternalControlChoice.NoAccess, ExternalControlModel.ChoiceOf(changed.Controller(Entry1, "dev-ctl-2"), RemoteControlRisk.ReadsUserData))
        Assert.Same(two, ExternalControlModel.ApplyChoice(two, Entry1, "dev-never-ticked", RemoteControlRisk.ReadsUserData, ExternalControlChoice.Ask))
        Assert.Null(ExternalControlModel.ApplyChoice(Nothing, Entry1, Device1, RemoteControlRisk.Safe, ExternalControlChoice.Ask))
    End Sub

    <Fact>
    Public Sub AllowAll_GrantsEveryNamedClassAlways_InOneWrite()
        Dim risks As RemoteControlRisk() = {RemoteControlRisk.Safe, RemoteControlRisk.ReadsUserData, RemoteControlRisk.LeavesMachine}
        Dim after As RemoteControlSettings = ExternalControlModel.AllowAll(RemoteControlTestKit.Ticked(), Entry1, Device1, risks)
        Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(after, Entry1, Device1, Key1)
        For Each risk As RemoteControlRisk In risks
            Assert.Equal(ExternalControlChoice.Always, ExternalControlModel.ChoiceOf(grant, risk))
            Assert.Equal(RemoteControlConsent.Always, grant.ConsentFor(risk))
        Next
        Assert.True(ExternalControlModel.AllAlways(grant, risks))
    End Sub

    <Fact>
    Public Sub AllowAll_ChangesNothingForNothingSettings_AnUntickedDevice_OrAnEmptyRiskList()
        Dim ticked As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Assert.Null(ExternalControlModel.AllowAll(Nothing, Entry1, Device1, {RemoteControlRisk.Safe}))
        Assert.Same(ticked, ExternalControlModel.AllowAll(ticked, Entry1, "dev-never-ticked", {RemoteControlRisk.Safe}))
        Assert.Same(ticked, ExternalControlModel.AllowAll(ticked, Entry1, Device1, New RemoteControlRisk() {}))
        Assert.Same(ticked, ExternalControlModel.AllowAll(ticked, Entry1, Device1, Nothing))
    End Sub

    <Fact>
    Public Sub AllAlways_IsTrueOnlyWhenEveryNamedClassIsAlreadyAlways()
        Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(RemoteControlTestKit.Ticked(), Entry1, Device1, Key1)
        Assert.False(ExternalControlModel.AllAlways(Nothing, {RemoteControlRisk.Safe}))
        Assert.False(ExternalControlModel.AllAlways(grant, {RemoteControlRisk.Safe, RemoteControlRisk.LeavesMachine}))
        Assert.False(ExternalControlModel.AllAlways(grant, New RemoteControlRisk() {}))
        Dim widened As RemoteControlGrant = ExternalControlModel.WithChoice(ExternalControlModel.WithChoice(grant, RemoteControlRisk.LeavesMachine, ExternalControlChoice.Always), RemoteControlRisk.Safe, ExternalControlChoice.Always)
        Assert.True(ExternalControlModel.AllAlways(widened, {RemoteControlRisk.Safe, RemoteControlRisk.LeavesMachine}))
    End Sub

    <Fact>
    Public Sub AllowAllDevices_TicksEveryListedDeviceAndGrantsEveryRiskAlways_InOneWrite()
        Dim risks As RemoteControlRisk() = {RemoteControlRisk.Safe, RemoteControlRisk.ReadsUserData, RemoteControlRisk.DevicePower}
        Dim controllers As ExternalControlController() = {
            New ExternalControlController(Device1, Key1, "Phone", True, String.Empty, "fms-android"),
            New ExternalControlController("dev-ctl-2", "key-2", "Tablet", False, String.Empty, "fms-windows"),
            New ExternalControlController("dev-ctl-3", "key-3-new", "Laptop", True, String.Empty, "fms-windows")}
        Dim initial As RemoteControlSettings = ExternalControlModel.Tick(RemoteControlTestKit.Ticked(), Entry1, "dev-ctl-3", "key-3-old", "Laptop")
        Dim after As RemoteControlSettings = ExternalControlModel.AllowAllDevices(initial, Entry1, controllers, risks)
        For Each controller As ExternalControlController In controllers
            Dim grant As RemoteControlGrant = ExternalControlModel.GrantOf(after, Entry1, controller.DeviceId, controller.KeyId)
            Assert.NotNull(grant)
            Assert.True(ExternalControlModel.AllAlways(grant, risks))
        Next
        Assert.Null(ExternalControlModel.GrantOf(after, Entry1, "dev-unlisted", "key-other"))
        Assert.True(ExternalControlModel.AllDevicesAlways(after, Entry1, controllers, risks))
    End Sub

    <Fact>
    Public Sub AllowAllDevices_ChangesNothingForNothingSettings_EmptyControllers_OrEmptyRisks()
        Dim ticked As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Dim controllers As ExternalControlController() = {
            New ExternalControlController(Device1, Key1, "Phone", True, String.Empty, "fms-android")}
        Assert.Null(ExternalControlModel.AllowAllDevices(Nothing, Entry1, controllers, {RemoteControlRisk.Safe}))
        Assert.Same(ticked, ExternalControlModel.AllowAllDevices(ticked, Entry1, Nothing, {RemoteControlRisk.Safe}))
        Assert.Same(ticked, ExternalControlModel.AllowAllDevices(ticked, Entry1, Array.Empty(Of ExternalControlController)(), {RemoteControlRisk.Safe}))
        Assert.Same(ticked, ExternalControlModel.AllowAllDevices(ticked, Entry1, controllers, New RemoteControlRisk() {}))
        Assert.Same(ticked, ExternalControlModel.AllowAllDevices(ticked, Entry1, controllers, Nothing))
    End Sub

    <Fact>
    Public Sub AllDevicesAlways_IsTrueOnlyWhenEveryListedDeviceAlreadyHoldsAlwaysForEveryRisk()
        Dim risks As RemoteControlRisk() = {RemoteControlRisk.Safe, RemoteControlRisk.LeavesMachine}
        Dim controllers As ExternalControlController() = {
            New ExternalControlController(Device1, Key1, "Phone", True, String.Empty, "fms-android"),
            New ExternalControlController("dev-ctl-2", "key-2", "Tablet", True, String.Empty, "fms-windows")}
        Dim ticked As RemoteControlSettings = RemoteControlTestKit.Ticked()
        Assert.False(ExternalControlModel.AllDevicesAlways(Nothing, Entry1, controllers, risks))
        Assert.False(ExternalControlModel.AllDevicesAlways(ticked, Entry1, Array.Empty(Of ExternalControlController)(), risks))
        Assert.False(ExternalControlModel.AllDevicesAlways(ticked, Entry1, controllers, New RemoteControlRisk() {}))
        Assert.False(ExternalControlModel.AllDevicesAlways(ticked, Entry1, controllers, risks))
        Dim onlyFirst As RemoteControlSettings = ExternalControlModel.AllowAll(ticked, Entry1, Device1, risks)
        Assert.False(ExternalControlModel.AllDevicesAlways(onlyFirst, Entry1, controllers, risks))
        Dim allDone As RemoteControlSettings = ExternalControlModel.AllowAllDevices(ticked, Entry1, controllers, risks)
        Assert.True(ExternalControlModel.AllDevicesAlways(allDone, Entry1, controllers, risks))
    End Sub

    <Theory>
    <InlineData(RemoteControlRisk.Safe, ExternalControlChoice.Always, False)>
    <InlineData(RemoteControlRisk.Safe, ExternalControlChoice.Ask, False)>
    <InlineData(RemoteControlRisk.Safe, ExternalControlChoice.NoAccess, False)>
    <InlineData(RemoteControlRisk.ReadsUserData, ExternalControlChoice.Always, True)>
    <InlineData(RemoteControlRisk.WritesUserData, ExternalControlChoice.Always, True)>
    <InlineData(RemoteControlRisk.LeavesMachine, ExternalControlChoice.Always, True)>
    <InlineData(RemoteControlRisk.ReadsUserData, ExternalControlChoice.Ask, False)>
    <InlineData(RemoteControlRisk.LeavesMachine, ExternalControlChoice.NoAccess, False)>
    Public Sub NeedsAlwaysConfirmation_IsTrueForAlwaysOnAnyClassButSafe(risk As RemoteControlRisk, choice As ExternalControlChoice, expected As Boolean)
        Assert.Equal(expected, ExternalControlModel.NeedsAlwaysConfirmation(risk, choice))
    End Sub

    ' ---- T3: presence -------------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub PresenceOf_IsOnlineWithNoTime_WhileTheDeviceIsOnline()
        Dim presence As ExternalControlPresence = ExternalControlModel.PresenceOf(True, "2026-11-20T12:00:00Z")
        Assert.True(presence.IsOnline)
        Assert.False(presence.OfflineSince.HasValue)
    End Sub

    <Fact>
    Public Sub PresenceOf_ReadsLastSeenOfAnOfflineDevice_AnyOffset()
        Dim utc As ExternalControlPresence = ExternalControlModel.PresenceOf(False, "2026-11-20T12:00:00Z")
        Assert.False(utc.IsOnline)
        Assert.Equal(New DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero), utc.OfflineSince.Value)
        Dim shifted As ExternalControlPresence = ExternalControlModel.PresenceOf(False, "2026-11-20T14:00:00+02:00")
        Assert.Equal(utc.OfflineSince.Value.UtcDateTime, shifted.OfflineSince.Value.UtcDateTime)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("not a time")>
    Public Sub PresenceOf_AnUnreadableLastSeen_IsOfflineWithNoTime(lastSeen As String)
        Dim presence As ExternalControlPresence = ExternalControlModel.PresenceOf(False, lastSeen)
        Assert.False(presence.IsOnline)
        Assert.False(presence.OfflineSince.HasValue)
    End Sub

    <Fact>
    Public Sub DeviceCaption_W19_UsesLastSeenForNonCommandOfflineControllerAndOfflineSinceForCommandControllers()
        Dim at As New DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)
        Dim formatted As String = at.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture)

        Dim viewerOnly As New ExternalControlController(Device1, Key1, "Viewer", False, "2026-11-20T12:00:00Z", "fms-android", declaresCommand:=False)
        Dim viewerCaption As String = ExternalControlModel.DeviceCaption(viewerOnly)
        Assert.Contains(ExternalControlWords.TextF(ExternalControlKeys.LastSeen, formatted), viewerCaption)
        Assert.DoesNotContain(ExternalControlWords.TextF(ExternalControlKeys.OfflineSince, formatted), viewerCaption)

        Dim commandController As New ExternalControlController(Device1, Key1, "Controller", False, "2026-11-20T12:00:00Z", "fms-android", declaresCommand:=True)
        Dim commandCaption As String = ExternalControlModel.DeviceCaption(commandController)
        Assert.Contains(ExternalControlWords.TextF(ExternalControlKeys.OfflineSince, formatted), commandCaption)
        Assert.DoesNotContain(ExternalControlWords.TextF(ExternalControlKeys.LastSeen, formatted), commandCaption)

        ' Target rows (C1) always declare command-v1 and keep offline-since.
        Dim target As New RemoteControlTargetDevice(Device1, "Phone", "fms-android", RemoteControlTransportKind.Server, False, "2026-11-20T12:00:00Z", "")
        Dim targetCaption As String = ExternalControlModel.TargetDeviceCaption(target)
        Assert.Contains(ExternalControlWords.TextF(ExternalControlKeys.OfflineSince, formatted), targetCaption)
    End Sub

    ' ---- T5: the log --------------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub ParseLogLine_ReadsTheLineTheWriterWrote_TimeNameIdVerbOutcome()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done()))
        Assert.NotNull(parsed)
        Assert.Equal(RemoteControlTestKit.Now0, parsed.Time)
        Assert.Equal(RemoteControlTestKit.ControllerName, parsed.DeviceName)
        Assert.Equal(Device1, parsed.DeviceId)
        Assert.True(parsed.Verified)
        Assert.Equal("go", parsed.Verb)
        Assert.Equal("done", parsed.Outcome)
    End Sub

    <Fact>
    Public Sub ParseLogLine_ANameThatHoldsAParenthesis_KeepsTheWholeName_TheIdIsTheLastParenthesis()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done(), name:="Phone (work)"))
        Assert.Equal("Phone (work)", parsed.DeviceName)
        Assert.Equal(Device1, parsed.DeviceId)
    End Sub

    <Fact>
    Public Sub ParseLogLine_ANameTheLogHasNoneFor_IsAQuestionMark_AndIsShownWithTheUnknownWord()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done(), name:=""))
        Assert.Equal("?", parsed.DeviceName)
        Assert.Contains("unknown - [go]: DONE", ExternalControlModel.FormatLine(parsed, FakeWords()))
    End Sub

    <Fact>
    Public Sub ParseLogLine_ASealedFailedLine_IsUnverified_WithTheClearIdAndNoVerb()
        Dim line As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0, "dev-clear-id-0123456789"))
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(line)
        Assert.NotNull(parsed)
        Assert.False(parsed.Verified)
        Assert.Equal("dev-clear-id-0123456789", parsed.DeviceId)
        Assert.Equal(String.Empty, parsed.DeviceName)
        Assert.Equal(String.Empty, parsed.Verb)
        Assert.Equal("sealed-failed", parsed.Outcome)
    End Sub

    <Fact>
    Public Sub ADeviceNamedUnverified_IsNotMistakenForAnUnopenedBox()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done(), name:="unverified"))
        Assert.True(parsed.Verified)
        Assert.Equal("unverified", parsed.DeviceName)
        Assert.Equal("done", parsed.Outcome)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("   ")>
    <InlineData("garbage")>
    <InlineData("not-a-time | controller=A (b) | verb=go | class=safe | outcome=done | exit=0 | args=- | unknownArgs=0 | values=0 redacted")>
    <InlineData("2026-11-20T12:00:00Z | verb=go | class=safe | outcome=done")>
    <InlineData("2026-11-20T12:00:00Z | controller=A (b) | class=safe | outcome=done | exit=0")>
    Public Sub ParseLogLine_ALineNotInTheLogShape_IsNothing(line As String)
        Assert.Null(ExternalControlModel.ParseLogLine(line))
    End Sub

    <Theory>
    <InlineData("done", "", "done")>
    <InlineData("accepted", "", "accepted")>
    <InlineData("busy", "", "busy")>
    <InlineData("failed", "", "failed")>
    <InlineData("failed", "no-such-thing", "failed")>
    <InlineData("refused", "not-permitted", "not-permitted")>
    <InlineData("refused", "declined", "declined")>
    <InlineData("refused", "expired", "expired")>
    <InlineData("refused", "unknown-verb", "unknown-verb")>
    <InlineData("refused", "bad-argument", "bad-argument")>
    <InlineData("refused", "power-cancelled", "power-cancelled")>
    <InlineData("refused", "too-large", "not-permitted")>
    <InlineData("refused", "", "not-permitted")>
    <InlineData("sealed-failed", "", "sealed-failed")>
    <InlineData("anything-else", "", "failed")>
    Public Sub OutcomeTokenOf_IsTheWordOfTheStatus_AndOfTheTargetsOwnRefusalReasons(status As String, reason As String, expected As String)
        Dim token As String = ExternalControlModel.OutcomeTokenOf(status, reason)
        Assert.Equal(expected, token)
        Assert.Contains(token, ExternalControlKeys.OutcomeTokens)
    End Sub

    <Fact>
    Public Sub ARefusalOfTheTargetsOwnTable_ReadsBackAsItsWord_FromTheRealLogLine()
        Dim cases As (RemoteControlRefusal, String)() = {
            (RemoteControlRefusal.NotPermitted, "not-permitted"), (RemoteControlRefusal.Declined, "declined"), (RemoteControlRefusal.Expired, "expired"),
            (RemoteControlRefusal.UnknownVerb, "unknown-verb"), (RemoteControlRefusal.BadArgument, "bad-argument"), (RemoteControlRefusal.TooLarge, "not-permitted")}
        For Each pair As (RemoteControlRefusal, String) In cases
            Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.FromRefusal(pair.Item1)))
            Assert.Equal(pair.Item2, parsed.Outcome)
        Next
    End Sub

    <Fact>
    Public Sub FormatLine_IsTimeNameDashSummaryColonOutcome_InTheInjectedWords()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done()))
        Assert.Equal("12:00:00 Phone of the person - [go]: DONE", ExternalControlModel.FormatLine(parsed, FakeWords()))
    End Sub

    <Fact>
    Public Sub FormatLine_AnUnverifiedLine_ShowsTheIdCutToEightWithTheMark_AndNoVerbPart()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(RemoteControlLogWriter.Describe(RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0, "dev-clear-id-0123456789")))
        Dim text As String = ExternalControlModel.FormatLine(parsed, FakeWords())
        Assert.Equal("12:00:00 dev-cl..?: SEALED-FAILED", text)
        Assert.DoesNotContain("0123456789", text)
        Assert.Equal("dev-cl..?", ExternalControlModel.CutWithDots("dev-clear-id-0123456789", 8) & ExternalControlModel.UnverifiedMark)
    End Sub

    <Fact>
    Public Sub FormatLine_AShortUnverifiedId_IsShownWholeWithTheMark()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(RemoteControlLogWriter.Describe(RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0, "dev-1")))
        Assert.Equal("12:00:00 dev-1?: SEALED-FAILED", ExternalControlModel.FormatLine(parsed, FakeWords()))
    End Sub

    <Fact>
    Public Sub FormatLine_WithoutInjectedWords_ShowsTheTokensAndTheVerbName_NeverThrows()
        Dim parsed As ExternalControlLogLine = ExternalControlModel.ParseLogLine(LineOf("{}", RemoteControlAnswer.Done()))
        Dim text As String = ExternalControlModel.FormatLine(parsed, Nothing)
        Assert.Contains("Phone of the person - go: done", text)
        Assert.Throws(Of ArgumentNullException)(Sub() ExternalControlModel.FormatLine(Nothing, FakeWords()))
    End Sub

    <Fact>
    Public Sub RecentLines_AreNewestFirst_WhateverTheOrderGiven_AndLinesOfOneSecondKeepTheLaterWrittenFirst()
        Dim t0 As DateTimeOffset = RemoteControlTestKit.Now0
        Dim older As String = LineOf("{}", RemoteControlAnswer.Done(), t0, verb:="status")
        Dim sameFirst As String = LineOf("{}", RemoteControlAnswer.Done(), t0.AddMinutes(5), verb:="go")
        Dim sameSecond As String = LineOf("{}", RemoteControlAnswer.FromRefusal(RemoteControlRefusal.Declined), t0.AddMinutes(5), verb:="go")
        Dim newest As String = LineOf("{}", RemoteControlAnswer.Done(), t0.AddMinutes(9), verb:="status")
        Dim lines As IReadOnlyList(Of String) = ExternalControlModel.RecentLines({sameFirst, older, sameSecond, newest}, FakeWords())
        Assert.Equal(4, lines.Count)
        Assert.Equal("12:09:00 Phone of the person - [status]: DONE", lines(0))
        Assert.Equal("12:05:00 Phone of the person - [go]: DECLINED", lines(1))
        Assert.Equal("12:05:00 Phone of the person - [go]: DONE", lines(2))
        Assert.Equal("12:00:00 Phone of the person - [status]: DONE", lines(3))
    End Sub

    <Fact>
    Public Sub RecentLines_ShowAtMostTwenty_TheNewestTwenty()
        Dim all As New List(Of String)()
        For minute As Integer = 0 To 29
            all.Add(LineOf("{}", RemoteControlAnswer.Done(), RemoteControlTestKit.Now0.AddMinutes(minute), verb:="status"))
        Next
        Dim lines As IReadOnlyList(Of String) = ExternalControlModel.RecentLines(all, FakeWords())
        Assert.Equal(ExternalControlModel.RecentLineLimit, lines.Count)
        Assert.Equal(20, lines.Count)
        Assert.StartsWith("12:29:00", lines(0))
        Assert.StartsWith("12:10:00", lines(19))
        Assert.Equal(3, ExternalControlModel.RecentLines(all, FakeWords(), 3).Count)
        Assert.Empty(ExternalControlModel.RecentLines(all, FakeWords(), 0))
    End Sub

    <Fact>
    Public Sub RecentLines_SkipALineNotInTheLogShape_AndItDoesNotCountTowardsTheLimit()
        Dim good As String = LineOf("{}", RemoteControlAnswer.Done())
        Dim lines As IReadOnlyList(Of String) = ExternalControlModel.RecentLines({"garbage", good, "", Nothing, "also garbage"}, FakeWords())
        Assert.Single(lines)
        Assert.Empty(ExternalControlModel.RecentLines(Nothing, FakeWords()))
    End Sub

    <Fact>
    Public Sub RecentLines_ASealedFailedLineIsListedBesideTheOthers_WithTheUnverifiedMark()
        Dim failed As String = RemoteControlLogWriter.Describe(RemoteControlLogWriter.SealedFailed(RemoteControlTestKit.Now0.AddMinutes(1), "dev-clear-id-0123456789"))
        Dim lines As IReadOnlyList(Of String) = ExternalControlModel.RecentLines({LineOf("{}", RemoteControlAnswer.Done()), failed}, FakeWords())
        Assert.Equal(2, lines.Count)
        Assert.Equal("12:01:00 dev-cl..?: SEALED-FAILED", lines(0))
        Assert.EndsWith("DONE", lines(1))
    End Sub

    <Fact>
    Public Sub NoLineOfTheList_CarriesAnArgumentValue_TheLogHasNone()
        Dim secret As String = "TOPSECRET-VALUE"
        Dim lines As IReadOnlyList(Of String) = ExternalControlModel.RecentLines({LineOf("{""target"":""" & secret & """}", RemoteControlAnswer.Done())}, FakeWords())
        Assert.Single(lines)
        Assert.DoesNotContain("TOPSECRET", lines(0))
    End Sub

    ' ---- T3: the command access table model -------------------------------------------------------------------------

    Private Shared Function AccessVerbs() As RemoteControlVerbInfo()
        Return New RemoteControlVerbInfo() {
            New RemoteControlVerbInfo("commands", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("version", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("exchange status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("resource list", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("share list", RemoteControlRisk.ReadsUserData, RemoteControlConfirm.Grant, Nothing),
            New RemoteControlVerbInfo("share add", RemoteControlRisk.WritesUserData, RemoteControlConfirm.Device, Nothing),
            New RemoteControlVerbInfo("device lock", RemoteControlRisk.DevicePower, RemoteControlConfirm.Grant, Nothing)}
    End Function

    Private Shared Function AccessSlots() As List(Of ExternalControlDeviceSlot)
        Return New List(Of ExternalControlDeviceSlot) From {
            New ExternalControlDeviceSlot("entry-1", "Exchange", False, New ExternalControlController("dev-1", "k1", "Phone", True, String.Empty, "fms-android")),
            New ExternalControlDeviceSlot("entry-1", "Exchange", False, New ExternalControlController("dev-2", "k2", "Tablet", False, String.Empty, "fms-windows"))}
    End Function

    <Fact>
    Public Sub AccessModel_BuildGroups_CollapsesFourBaseVerbsIntoRowBasics_AndOrdersClasses()
        Dim verbs As RemoteControlVerbInfo() = AccessVerbs()
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = ExternalControlAccessModel.BuildGroups(
            verbs, Function(v) "desc:" & v, "Basics row")

        Assert.Equal(4, groups.Count)
        Assert.Equal("class-safe", groups(0).ClassKey)
        Assert.Equal(2, groups(0).Rows.Count)
        Assert.Equal(ExternalControlAccessModel.BasicsRowId, groups(0).Rows(0).RowId)
        Assert.Equal(4, groups(0).Rows(0).Verbs.Count)
        Assert.Equal("resource-list", groups(0).Rows(1).RowId)
        Assert.True(groups(2).AllDeviceConfirm)
        Assert.True(groups(2).Rows(0).IsDeviceConfirm)
    End Sub

    <Fact>
    Public Sub AccessModel_SummarizeAndResolveSelection_FollowContractRules()
        Dim verbs As RemoteControlVerbInfo() = AccessVerbs()
        Dim slots As List(Of ExternalControlDeviceSlot) = AccessSlots()
        Dim emptyMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal)

        Assert.Equal(ExternalControlDeviceSummary.None, ExternalControlAccessModel.SummarizeDevice(Nothing, verbs))
        Assert.Equal(ExternalControlAccessModel.AllDevicesPickerId, ExternalControlAccessModel.ResolveSelection(Nothing, slots, emptyMap, verbs))

        Dim safeOnlyGrant As RemoteControlGrant = RemoteControlGrant.EmptyController("dev-1", "k1", "Phone", verbs) _
            .WithClassLevel(RemoteControlRisk.Safe, RemoteControlGrantLevel.Always, verbs)
        Assert.Equal(ExternalControlDeviceSummary.Safe, ExternalControlAccessModel.SummarizeDevice(safeOnlyGrant, verbs))

        Dim oneGrantedMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal) From {
            {"entry-1", RemoteControlSettings.Off.WithController("entry-1", safeOnlyGrant)}}
        Assert.Equal(slots(0).PickerId, ExternalControlAccessModel.ResolveSelection(Nothing, slots, oneGrantedMap, verbs))

        Dim allGrant As RemoteControlGrant = RemoteControlGrant.EmptyController("dev-1", "k1", "Phone", verbs) _
            .WithAllLevels(RemoteControlGrantLevel.Always, verbs)
        Assert.Equal(ExternalControlDeviceSummary.All, ExternalControlAccessModel.SummarizeDevice(allGrant, verbs))

        Dim customGrant As RemoteControlGrant = allGrant.WithVerb(verbs(7), RemoteControlGrantLevel.NoAccess, verbs)
        Assert.Equal(ExternalControlDeviceSummary.Custom, ExternalControlAccessModel.SummarizeDevice(customGrant, verbs))
    End Sub

    <Fact>
    Public Sub AccessModel_BulkOperations_CountRowTransitions_DisableNoOps_AndTrackConfirmation()
        Dim verbs As RemoteControlVerbInfo() = AccessVerbs()
        Dim slots As List(Of ExternalControlDeviceSlot) = AccessSlots()
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = ExternalControlAccessModel.BuildGroups(verbs, Nothing, "Basics row")
        Dim settingsMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal) From {
            {"entry-1", RemoteControlSettings.Off}}

        ' Deny all is a no-op when already empty.
        Dim denyNoOp As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.DenyAll, ExternalControlAccessModel.AllDevicesPickerId, slots, settingsMap, verbs, groups)
        Assert.Equal(0, denyNoOp.ChangedLevelsCount)

        ' Safe only across 2 devices: row-basics (1) + resource list (1) per device = 4 logical row changes.
        Dim safePlan As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.SafeOnly, ExternalControlAccessModel.AllDevicesPickerId, slots, settingsMap, verbs, groups)
        Assert.Equal(4, safePlan.ChangedLevelsCount)
        Assert.Empty(safePlan.RaisedNonSafeRisks)
        Assert.True(safePlan.ShowsUndo)

        ' Allow all raises non-safe confirm:grant classes to always, clamps device-confirm verb to ask.
        Dim allowPlan As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.AllowAll, slots(0).PickerId, slots, settingsMap, verbs, groups)
        Assert.Contains(RemoteControlRisk.ReadsUserData, allowPlan.RaisedNonSafeRisks)
        Assert.Contains(RemoteControlRisk.DevicePower, allowPlan.RaisedNonSafeRisks)
        Assert.DoesNotContain(RemoteControlRisk.WritesUserData, allowPlan.RaisedNonSafeRisks)
        Dim dev1 As RemoteControlGrant = allowPlan.NextByEntry("entry-1").Controller("entry-1", "dev-1")
        Assert.Equal(RemoteControlGrantLevel.Ask, dev1.LevelFor(verbs(6), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, dev1.LevelFor(verbs(7), verbs))

        ' CopyToAll copies dev-1 to dev-2 and asks once for raised non-safe always classes.
        Dim copyPlan As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.CopyToAll, slots(0).PickerId, slots, allowPlan.NextByEntry, verbs, groups)
        Assert.True(copyPlan.ChangedLevelsCount > 0)
        Assert.Contains(RemoteControlRisk.DevicePower, copyPlan.RaisedNonSafeRisks)
    End Sub

    <Fact>
    Public Sub AccessModel_NewDevicesTemplate_And_BulkAllToAll_FollowW11AndW22()
        Dim verbs As RemoteControlVerbInfo() = AccessVerbs()
        Dim slots As List(Of ExternalControlDeviceSlot) = AccessSlots()
        Dim groups As IReadOnlyList(Of ExternalControlCommandGroup) = ExternalControlAccessModel.BuildGroups(verbs, Nothing, "Basics row")
        Dim settingsMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal) From {
            {"entry-1", RemoteControlSettings.Off}}

        ' Picking new-devices stays selected and starts at no-access.
        Assert.Equal(ExternalControlAccessModel.NewDevicesPickerId,
                     ExternalControlAccessModel.ResolveSelection(ExternalControlAccessModel.NewDevicesPickerId, slots, settingsMap, verbs))
        Assert.Equal(ExternalControlDeviceSummary.None,
                     ExternalControlAccessModel.SummarizeNewDevices({"entry-1"}, settingsMap, verbs))

        ' CopyToAll on new-devices is a no-op and never overwrites template.
        Dim copyNew As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.CopyToAll, ExternalControlAccessModel.NewDevicesPickerId, slots, settingsMap, verbs, groups, {"entry-1"})
        Assert.Equal(0, copyNew.ChangedLevelsCount)

        ' AllowAllToAll from any selection sets both listed devices and new-devices to always (clamping confirm: device to ask).
        Dim allToAll As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.AllowAllToAll, slots(0).PickerId, slots, settingsMap, verbs, groups, {"entry-1"})
        Assert.True(allToAll.IsBulkAllToAll)
        Assert.True(allToAll.ShowsUndo)
        Assert.Contains("entry-1", allToAll.TemplateChangedEntries)
        Assert.Contains(RemoteControlRisk.ReadsUserData, allToAll.RaisedNonSafeRisks)
        Assert.Contains(RemoteControlRisk.DevicePower, allToAll.RaisedNonSafeRisks)
        Assert.DoesNotContain(RemoteControlRisk.WritesUserData, allToAll.RaisedNonSafeRisks)

        Dim nextSettings As RemoteControlSettings = allToAll.NextByEntry("entry-1")
        Assert.Equal(RemoteControlGrantLevel.Ask, nextSettings.Controller("entry-1", "dev-1").LevelFor(verbs(6), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, nextSettings.Controller("entry-1", "dev-1").LevelFor(verbs(7), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, nextSettings.Controller("entry-1", "dev-2").LevelFor(verbs(7), verbs))
        Dim tpl As RemoteControlGrant = nextSettings.NewDeviceTemplate("entry-1")
        Assert.NotNull(tpl)
        Assert.Equal(RemoteControlGrantLevel.Ask, tpl.LevelFor(verbs(6), verbs))
        Assert.Equal(RemoteControlGrantLevel.Always, tpl.LevelFor(verbs(7), verbs))

        ' Disabled only when both listed devices and new-devices are already maxed.
        Dim afterMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal) From {{"entry-1", nextSettings}}
        Assert.Equal(0, ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.AllowAllToAll, slots(0).PickerId, slots, afterMap, verbs, groups, {"entry-1"}).ChangedLevelsCount)

        ' Diverging multi-entry templates report mixed on row state and Custom summary.
        Dim multiMap As New Dictionary(Of String, RemoteControlSettings)(StringComparer.Ordinal) From {
            {"entry-1", nextSettings},
            {"entry-2", RemoteControlSettings.Off}}
        Assert.Equal(ExternalControlDeviceSummary.Custom,
                     ExternalControlAccessModel.SummarizeNewDevices({"entry-1", "entry-2"}, multiMap, verbs))
        Dim rowState As ExternalControlRowState = ExternalControlAccessModel.RowState(
            ExternalControlAccessModel.NewDevicesPickerId, groups(0).Rows(0), slots, {"entry-1", "entry-2"}, multiMap, verbs)
        Assert.True(rowState.IsMixed)

        ' Disabling new-devices via DenyAll clears only the template, leaving existing devices intact.
        Dim denyTpl As ExternalControlAccessChangePlan = ExternalControlAccessModel.PlanBulkOperation(
            ExternalControlBulkOperation.DenyAll, ExternalControlAccessModel.NewDevicesPickerId, slots, afterMap, verbs, groups, {"entry-1"})
        Assert.True(denyTpl.IsNewDevicesTarget)
        Assert.Null(denyTpl.NextByEntry("entry-1").NewDeviceTemplate("entry-1"))
        Assert.NotNull(denyTpl.NextByEntry("entry-1").Controller("entry-1", "dev-1"))
    End Sub

End Class
#End If
