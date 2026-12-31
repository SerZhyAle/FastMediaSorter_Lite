Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Xunit

''' <summary>Pure model facts for slices 10-C and 10-D (<see cref="OverviewPage"/>, <see cref="FirstStepsGroup"/>).</summary>
<Collection("UiSerial")>
Public Class OverviewPageTests

    <Fact>
    Public Sub Attention_omits_NotChecked_lines_and_orders_failures_worst_first()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("all-failing", "sharing-exchange")
            Dim page As SettingsPage = OverviewPage.Build(ctx)
            Dim attention As SettingGroup = page.Groups.Single(Function(g) g.Id = "attention")
            Dim rows As SettingBase() = attention.DynamicRows.Invoke()

            Assert.NotEmpty(rows)
            Assert.All(rows, Sub(r) Assert.StartsWith("attention.", r.Id, StringComparison.Ordinal))
            Assert.Equal("attention.firewall", rows(0).Id)
            Assert.Equal("attention.internet", rows(1).Id)
            Assert.Equal("attention.account", rows(2).Id)
            Assert.Equal("attention.local-exchange-server", rows(3).Id)
            Assert.Equal("attention.schedule-paused", rows(4).Id)

            Dim notCheckedCtx As ManagerPageContext = ManagerFixture.Context("not-checked", "sharing-exchange")
            Dim notCheckedPage As SettingsPage = OverviewPage.Build(notCheckedCtx)
            Dim notCheckedAttention As SettingGroup = notCheckedPage.Groups.Single(Function(g) g.Id = "attention")
            Assert.Empty(notCheckedAttention.DynamicRows.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub ChecksSummary_covers_all_four_combinations()
        Using SceneLanguage.Apply("ru")
            Dim okLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Works, .Check = DiagnosticCheck.Autostart}
            Dim failLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Fails, .Check = DiagnosticCheck.Firewall}
            Dim failLine2 As New DiagnosticLine With {.Verdict = DiagnosticVerdict.Fails, .Check = DiagnosticCheck.Account}
            Dim unkLine As New DiagnosticLine With {.Verdict = DiagnosticVerdict.NotChecked, .Check = DiagnosticCheck.Internet}

            Dim allOk = MakeSnap({okLine})
            Dim oneFail = MakeSnap({okLine, failLine})
            Dim multiFail = MakeSnap({okLine, failLine, failLine2})
            Dim someUnk = MakeSnap({okLine, unkLine})
            Dim bothOne = MakeSnap({okLine, failLine, unkLine})
            Dim bothMany = MakeSnap({okLine, failLine, failLine2, unkLine})

            Assert.Equal(Localization.TF("{0} в порядке", 1), OverviewPage.ChecksSummary(allOk))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требует внимания", 1, 1), OverviewPage.ChecksSummary(oneFail))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требуют внимания", 1, 2), OverviewPage.ChecksSummary(multiFail))
            Assert.Equal(Localization.TF("{0} в порядке · не проверено: {1}", 1, 1), OverviewPage.ChecksSummary(someUnk))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требует внимания · не проверено: {2}", 1, 1, 1), OverviewPage.ChecksSummary(bothOne))
            Assert.Equal(Localization.TF("{0} в порядке · {1} требуют внимания · не проверено: {2}", 1, 2, 1), OverviewPage.ChecksSummary(bothMany))
        End Using
    End Sub

    <Fact>
    Public Sub Checks_group_stays_collapsed_omits_per_row_timestamp_and_unifies_exchange_caption()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("all-failing", "sharing-exchange")
            Dim page As SettingsPage = OverviewPage.Build(ctx)

            Dim checks As SettingGroup = page.Groups.Single(Function(g) g.Id = "checks")
            Assert.False(checks.InitiallyOpen)
            Assert.Null(checks.OpenWhen)
            For Each r As StateSetting In checks.DynamicRows.Invoke().Cast(Of StateSetting)()
                Assert.DoesNotContain("проверено в", r.Text.Invoke(), StringComparison.Ordinal)
            Next

            Dim state As SettingGroup = page.Groups.Single(Function(g) g.Id = "state")
            Dim serverRow As StateSetting = DirectCast(state.DynamicRows.Invoke().Single(Function(r) r.Id = "state.exchange-server"), StateSetting)
            Assert.Equal(Localization.T("Сервер обмена"), serverRow.Caption)
        End Using
    End Sub

    <Fact>
    Public Sub ShellStatus_returns_host_background_line_even_before_first_snapshot()
        Using SceneLanguage.Apply("ru")
            Dim userCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            userCtx.Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshot.Empty)
            userCtx.NetworkServiceHost = False
            Assert.Equal(OverviewState.BackgroundHostLine(False), ShellStatus.Current(userCtx).Text)

            Dim svcCtx As ManagerPageContext = ManagerFixture.Context("default", "server")
            svcCtx.Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshot.Empty)
            svcCtx.NetworkServiceHost = True
            Assert.Equal(OverviewState.BackgroundHostLine(True), ShellStatus.Current(svcCtx).Text)
        End Using
    End Sub

    <Fact>
    Public Sub GroupOrder_returns_all_three_orders_of_structure_4_2()
        Using SceneLanguage.Apply("ru")
            Dim freshCtx = ManagerFixture.Context("fresh", "sharing")
            Assert.Equal({"my-devices", "first-steps", "state", "attention", "checks", "counters"}, OverviewPage.GroupOrder(freshCtx))

            Dim halfCtx = ManagerFixture.Context("half", "sharing")
            Assert.Equal({"my-devices", "state", "attention", "first-steps", "checks", "counters"}, OverviewPage.GroupOrder(halfCtx))

            Dim completeCtx = ManagerFixture.Context("complete", "sharing")
            Assert.Equal({"my-devices", "state", "attention", "checks", "counters", "first-steps"}, OverviewPage.GroupOrder(completeCtx))

            Dim dismissedCtx = ManagerFixture.Context("dismissed", "sharing")
            Assert.Equal({"my-devices", "state", "attention", "checks", "counters", "first-steps"}, OverviewPage.GroupOrder(dismissedCtx))
        End Using
    End Sub

    <Fact>
    Public Async Function Overview_shows_my_devices_and_add_device_in_all_three_states_and_open_files_when_linked() As Task
        Using SceneLanguage.Apply("en")
            ' 1. Clean (signed out)
            Dim cleanCtx As ManagerPageContext = ManagerFixture.Context("fresh", "sharing-exchange")
            Dim cleanGroup As SettingGroup = OverviewPage.Build(cleanCtx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Assert.Contains(cleanGroup.Commands, Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd)
            Assert.Contains(cleanGroup.DynamicRows.Invoke(), Function(r) r.Id = "overview.my-devices.empty")

            ' 2. Signed in by password, no linked peers yet
            Dim signedInCtx As ManagerPageContext = ManagerFixture.Context("empty", "sharing-exchange")
            Dim signedInGroup As SettingGroup = OverviewPage.Build(signedInCtx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Assert.Contains(signedInGroup.Commands, Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd)
            Assert.Contains(signedInGroup.DynamicRows.Invoke(), Function(r) r.Id = "overview.my-devices.empty")

            ' 3. Linked with peers (one with storage, one without)
            Dim linkedCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim peerWithStorage As New ManagerMyDeviceItem("dev-nas", "Home PC", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                           ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                           offersCommand:=True, declaresCircle:=True)
            Dim peerNoStorage As New ManagerMyDeviceItem("dev-phone", "Pixel 8", "fms-android", ExchangeWire.PresenceOffline, String.Empty,
                                                         ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=False, primaryResourceId:=String.Empty,
                                                         offersCommand:=True, declaresCircle:=True)
            linkedCtx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {peerWithStorage, peerNoStorage}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim openedPeer As String = Nothing
            linkedCtx.OpenPeerFilesAction = Function(m, s)
                                                openedPeer = m.DeviceId
                                                Return Task.CompletedTask
                                            End Function

            Dim linkedGroup As SettingGroup = OverviewPage.Build(linkedCtx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Assert.Contains(linkedGroup.Commands, Function(c) c.Id = ExternalControlElementIds.MyDevicesAdd)
            Dim linkedRows As StateSetting() = linkedGroup.DynamicRows.Invoke().Cast(Of StateSetting)().ToArray()
            Assert.Equal(2, linkedRows.Length)
            Dim homeRow As StateSetting = linkedRows.Single(Function(r) r.Caption = "Home PC")
            Assert.NotNull(homeRow.Command)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles), homeRow.Command.Caption)
            Await homeRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession()))
            Assert.Equal("dev-nas", openedPeer)
            Dim phoneRow As StateSetting = linkedRows.Single(Function(r) r.Caption = "Pixel 8")
            Assert.Null(phoneRow.Command)
        End Using
    End Function

    <Fact>
    Public Async Function FirstSteps_exchange_account_step_opens_link_screen() As Task
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("fresh", "sharing-exchange")
            Dim linkOpened As Boolean = False
            ctx.OpenLinkScreenAction = Function(s)
                                           linkOpened = True
                                           Return Task.CompletedTask
                                       End Function
            Dim group As SettingGroup = FirstStepsGroup.Build(ctx)
            Dim stepRow As StepSetting = DirectCast(group.Rows.Single(Function(r) r.Id = "step.exchange-account"), StepSetting)
            Assert.Equal(ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd), stepRow.Command.Caption)
            Await stepRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession()))
            Assert.True(linkOpened)
        End Using
    End Function

    <Theory>
    <InlineData("sharing", 6, 5)>
    <InlineData("scheduling-only", 2, 2)>
    <InlineData("sharing-exchange", 7, 5)>
    <InlineData("store", 5, 4)>
    <InlineData("server", 6, 5)>
    Public Sub FirstSteps_visible_row_counts_and_required_counts_match_set(setId As String, expectedVisible As Integer, expectedRequired As Integer)
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("fresh", setId)
            ctx.ExchangeServerGateOpen = Function() True
            Dim group As SettingGroup = FirstStepsGroup.Build(ctx)

            Dim visible As Integer = group.Rows.Count(Function(r) r.VisibleWhen Is Nothing OrElse r.VisibleWhen.Invoke())
            Assert.Equal(expectedVisible, visible)

            Dim expectedDone As Integer = If(String.Equals(setId, "store", StringComparison.Ordinal), 1, 0)
            Dim summary As String = group.Summary.Invoke()
            Assert.Equal(Localization.TF("Сделано: {0} из {1}", expectedDone, expectedRequired), summary)
        End Using
    End Sub

    <Fact>
    Public Async Function FirstSteps_hide_writes_through_seam_without_touching_registry() As Task
        Using SceneLanguage.Apply("ru")
            Dim written As Boolean? = Nothing
            Dim ctx As ManagerPageContext = ManagerFixture.Context("half", "sharing")
            ctx.WriteFirstStepsDismissed = Sub(v) written = v
            Dim group As SettingGroup = FirstStepsGroup.Build(ctx)
            Dim hideCmd As KitCommand = group.HeaderCommands.Single(Function(c) c.Id = "first-steps-hide")
            Dim session As New FixtureSession()

            Await hideCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))

            Assert.True(written.HasValue AndAlso written.Value)
            Assert.NotEmpty(session.Notices)
        End Using
    End Function

    <Fact>
    Public Sub FirstSteps_hides_server_features_enable_action_when_done()
        Using SceneLanguage.Apply("ru")
            Dim offCtx As ManagerPageContext = ManagerFixture.Context("fresh", "sharing")
            Dim offGroup As SettingGroup = FirstStepsGroup.Build(offCtx)
            Dim offStep As StepSetting = DirectCast(offGroup.Rows.Single(Function(r) r.Id = "step.server-features"), StepSetting)
            Assert.NotNull(offStep.Command.Visible)
            Assert.True(offStep.Command.Visible.Invoke())

            Dim onCtx As ManagerPageContext = ManagerFixture.Context("complete", "sharing")
            Dim onGroup As SettingGroup = FirstStepsGroup.Build(onCtx)
            Dim onStep As StepSetting = DirectCast(onGroup.Rows.Single(Function(r) r.Id = "step.server-features"), StepSetting)
            Assert.NotNull(onStep.Command.Visible)
            Assert.False(onStep.Command.Visible.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub FirstSteps_unknown_worker_fact_is_never_complete()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("not-checked", "sharing")
            Dim state As FirstStepsState = FirstStepsModel.StateFor(AddressOf ctx.Parts.Has, ctx.Snapshot.Current.Steps)
            Assert.False(state.Complete)
        End Using
    End Sub

    Private Shared Function MakeSnap(lines As DiagnosticLine()) As ManagerSnapshot
        Return New ManagerSnapshot(
            New DateTime(2026, 11, 25, 14, 2, 0),
            Nothing,
            lines,
            New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal),
            New SharingCounters(),
            New StepFacts(),
            "",
            TrayState.Idle,
            lines.Count(Function(l) l.Verdict = DiagnosticVerdict.Fails),
            OverviewMark.Working,
            False,
            0,
            False,
            "",
            New ScheduledHeadFact(),
            False,
            False,
            ExchangeRunKind.Unreadable,
            lines.Where(Function(l) l.Verdict = DiagnosticVerdict.Fails).ToList())
    End Function

    ' --- FMSWIN-1493: pre-link drives offer & remote folders-only hint on Overview --------------------------

    Private NotInheritable Class PreLinkMemoryPort
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(Values.TryGetValue(If(name, String.Empty), v), v, String.Empty)
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Values(If(name, String.Empty)) = If(value, String.Empty)
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Values.Remove(If(name, String.Empty))
        End Sub
    End Class

    Private Shared Function PreLinkManager(port As PreLinkMemoryPort) As PersonalOfferedManager
        port.Values(PersonalOfferedStore.ValueName) =
            "{""v"":1,""mode"":""edited"",""startedFromPreLink"":true,""servedKnown"":true,""entries"":[" &
            "{""HostPath"":""D:\\A"",""Name"":""A"",""IsReadOnly"":false,""IsDrive"":false}," &
            "{""HostPath"":""D:\\B"",""Name"":""B"",""IsReadOnly"":false,""IsDrive"":false}," &
            "{""HostPath"":""D:\\C"",""Name"":""C"",""IsReadOnly"":false,""IsDrive"":false}," &
            "{""HostPath"":""D:\\D"",""Name"":""D"",""IsReadOnly"":false,""IsDrive"":false}]}"
        Return New PersonalOfferedManager(
            New PersonalOfferedStore(port),
            Function() New PersonalOfferedDrive() {
                New PersonalOfferedDrive("C:\", "System", IO.DriveType.Fixed),
                New PersonalOfferedDrive("E:\", "Archive", IO.DriveType.Fixed)},
            Function() Array.Empty(Of String)(),
            Function(p) New ShareRootParams(),
            Function(p, v) True,
            Function(f, b) Task.CompletedTask,
            Function() True)
    End Function

    <Fact>
    Public Async Function Overview_shows_prelink_drives_offer_once_and_dismisses_on_accept_or_keep() As Task
        Using SceneLanguage.Apply("en")
            ' Path 1: Keep as it is
            Dim keepPort As New PreLinkMemoryPort()
            Dim keepCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            keepCtx.OfferedFolders = PreLinkManager(keepPort)
            Dim keepGroup As SettingGroup = OverviewPage.Build(keepCtx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Dim keepRow As ActionSetting = keepGroup.DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Id = "overview.my-devices.pre-link-drives-offer")
            Assert.Equal("Your devices see 4 folders of this computer. Open all drives too?", keepRow.Caption)
            Assert.Equal("Open all drives", keepRow.Commands(0).Caption)
            Assert.Equal("Keep as it is", keepRow.Commands(1).Caption)
            Await keepRow.Commands(1).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession()))
            Assert.DoesNotContain(keepGroup.DynamicRows.Invoke(), Function(r) r.Id = "overview.my-devices.pre-link-drives-offer")
            Assert.True(New PersonalOfferedStore(keepPort).Load().PreLinkDrivesOfferDismissed)

            ' Path 2: Open all drives
            Dim acceptPort As New PreLinkMemoryPort()
            Dim acceptCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            acceptCtx.OfferedFolders = PreLinkManager(acceptPort)
            Dim acceptGroup As SettingGroup = OverviewPage.Build(acceptCtx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Dim acceptRow As ActionSetting = acceptGroup.DynamicRows.Invoke().OfType(Of ActionSetting)().Single(Function(r) r.Id = "overview.my-devices.pre-link-drives-offer")
            Await acceptRow.Commands(0).Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession()))
            Assert.DoesNotContain(acceptGroup.DynamicRows.Invoke(), Function(r) r.Id = "overview.my-devices.pre-link-drives-offer")
            Assert.True(New PersonalOfferedStore(acceptPort).Load().PreLinkDrivesOfferDismissed)
            Assert.Contains(acceptCtx.OfferedFolders.ResolveEntries(), Function(e) String.Equals(e.HostPath, "C:\", StringComparison.OrdinalIgnoreCase))
        End Using
    End Function

    <Fact>
    Public Sub Overview_shows_folders_not_open_hint_for_windows_folders_only_peer_and_clears_with_drive()
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim foldersOnly As New ManagerMyDeviceItem("dev-sz", "SZAMEDIA", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                       ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                       offersCommand:=True, declaresCircle:=True, offeredFolderCount:=4, offeredDriveCount:=0)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {foldersOnly}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim group As SettingGroup = OverviewPage.Build(ctx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
            Dim row1 As StateSetting = group.DynamicRows.Invoke().OfType(Of StateSetting)().Single(Function(r) r.Caption = "SZAMEDIA")
            Assert.Contains("4 folders, drives not open", row1.Text.Invoke())

            Dim withDrive As New ManagerMyDeviceItem("dev-sz", "SZAMEDIA", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                     ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                     offersCommand:=True, declaresCircle:=True, offeredFolderCount:=4, offeredDriveCount:=1)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, True, False, False,
                {withDrive}, Array.Empty(Of ManagerMyDeviceItem)(), "dev-self")
            Dim row2 As StateSetting = group.DynamicRows.Invoke().OfType(Of StateSetting)().Single(Function(r) r.Caption = "SZAMEDIA")
            Assert.DoesNotContain("drives not open", row2.Text.Invoke())
        End Using
    End Sub

    <Fact>
    Public Sub Overview_account_line_shows_connected_as_soon_as_device_list_arrives()
        Using SceneLanguage.Apply("en")
            Dim parts As New Dictionary(Of String, SnapshotPart)(StringComparer.Ordinal) From {
                {"exchange-account", New SnapshotPart With {
                    .Id = "exchange-account",
                    .Words = Localization.T("подключение.."),
                    .Mark = OverviewMark.Attention,
                    .Busy = True}}}
            Dim connectingSnap As New ManagerSnapshot(
                New DateTime(2026, 12, 29, 15, 12, 0),
                Nothing,
                Array.Empty(Of DiagnosticLine)(),
                parts,
                New SharingCounters(),
                New StepFacts(),
                "",
                TrayState.Idle,
                0,
                OverviewMark.Attention,
                False,
                0,
                False,
                "",
                New ScheduledHeadFact(),
                False,
                False,
                ExchangeRunKind.Unreadable,
                Array.Empty(Of DiagnosticLine)())

            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            ctx.Snapshot = ManagerSnapshotService.ForTests(connectingSnap)
            ctx.ReadAccountStatus = Function() New ExchangeDeviceStatus(True, ExchangeAgentState.Connecting, "", Array.Empty(Of String)(), "d-self", "STAGING", "sza", "host:8443", ExchangeCertificateKind.CaSigned, "")
            Dim peer As New ManagerMyDeviceItem("dev-w25", "W25", ExchangeWire.ProductWindows, ExchangeWire.PresenceOnline, String.Empty,
                                                ExchangeKitMyDeviceStatus.LinkedMember, 1UI, hasOfferedStorage:=True, primaryResourceId:="r1",
                                                offersCommand:=True, declaresCircle:=True)
            ctx.ReadMyDevicesSnapshot = Function() New ManagerMyDevicesSnapshot(
                True, True, RemoteControlAccessMode.Personal, False, False, False,
                {peer}, Array.Empty(Of ManagerMyDeviceItem)(), "d-self")

            Dim page As SettingsPage = OverviewPage.Build(ctx)
            Dim stateGrp As SettingGroup = page.Groups.Single(Function(g) g.Id = "state")
            Dim accountRow As StateSetting = DirectCast(stateGrp.DynamicRows.Invoke().Single(Function(r) r.Id = "state.exchange-account"), StateSetting)
            Assert.Equal(Localization.T("подключено"), accountRow.Text.Invoke())
            Assert.Equal(Tone.Ok, accountRow.Tone.Invoke())
            Assert.False(accountRow.Busy.Invoke())

            ' A real failure state (OverviewMark.Problem) is never overridden to connected.
            Dim problemPart As New SnapshotPart With {
                .Id = "exchange-account",
                .Words = Localization.T("нужно войти снова"),
                .Mark = OverviewMark.Problem}
            Dim kept As SnapshotPart = OverviewPage.ReconcileAccountPart(ctx, problemPart)
            Assert.Equal(OverviewMark.Problem, kept.Mark)
            Assert.Equal(problemPart.Words, kept.Words)
        End Using
    End Sub

End Class
