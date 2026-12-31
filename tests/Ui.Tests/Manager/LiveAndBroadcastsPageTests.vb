Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace Manager

    ''' <summary>Targeted model and behavior tests for stages 16-B..16-E (FMSWIN-0470).</summary>
    Public Class LiveAndBroadcastsPageTests

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub LiveChip_spec_carries_chip_kind_danger_tone_zero_timeout_and_air_toggle()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("expanded", "sharing")
            Dim savedOpen As Action(Of String) = LiveChip.OpenPage
            Try
                LiveChip.OpenPage = Sub(id)
                                    End Sub
                Dim spec As NoticeSpec = LiveChip.Spec(ctx)
                Assert.Equal("live_chip", spec.Id)
                Assert.Equal(NoticeKind.Chip, spec.Kind)
                Assert.Equal(Tone.Danger, spec.Tone)
                Assert.Equal(TimeSpan.Zero, spec.Timeout)
                Assert.NotNull(spec.Commands)
                Assert.InRange(spec.Commands.Length, 1, 2)
                Assert.Equal(LivePage.AirToggle(ctx).Id, spec.Commands(0).Id)
                Assert.Equal("air_toggle", spec.Commands(0).Id)
            Finally
                LiveChip.OpenPage = savedOpen
            End Try
        End Sub

        <Theory> <Trait("Kind", "UiModel")>
        <InlineData("share-main", "live", True, True)>
        <InlineData("share-main", "live", False, False)>
        <InlineData("share-main", "folders", True, False)>
        <InlineData("exchange-server", "live", True, False)>
        Public Sub LiveChip_counts_the_live_page_only_when_share_main_is_in_front(windowId As String, pageId As String,
                                                                                 isActive As Boolean, expected As Boolean)
            Assert.Equal(expected, LiveChip.IsLivePage(windowId, pageId, isActive))
        End Sub

        <Fact>
        Public Sub ShareMain_tree_declares_live_then_broadcasts_under_sec_broadcasts()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim tree As NavTree = ManagerUiCatalog.ShareMainTree(ctx)
            Dim sec As NavSection = tree.Sections.First(Function(s) s.Id = "sec-broadcasts")
            Dim ids As String() = sec.Entries.Select(Function(e) e.Id).ToArray()
            Assert.Equal(New String() {"live", "broadcasts"}, ids)
            Assert.Equal(Availability.Ready, sec.Entries(0).Availability.Invoke())
            Assert.Equal(Availability.Ready, sec.Entries(1).Availability.Invoke())
        End Sub

        <Fact>
        Public Sub Broadcasts_is_absent_when_gate_off_while_live_stays_ready()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("off", "sharing")
            Dim tree As NavTree = ManagerUiCatalog.ShareMainTree(ctx)
            Dim sec As NavSection = tree.Sections.First(Function(s) s.Id = "sec-broadcasts")
            Assert.Equal(Availability.Ready, sec.Entries(0).Availability.Invoke())
            Assert.Equal(Availability.Absent, sec.Entries(1).Availability.Invoke())
        End Sub

        <Fact>
        Public Sub Live_page_declares_four_groups_in_order_and_pending_draft_disables_start()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("pending", "sharing")
            Dim node As PageNode = LivePage.Node(ctx)
            Dim page As SettingsPage = DirectCast(node.Content.Invoke(), SettingsPage)
            Assert.Equal(New String() {"air", "source", "handover", "options"}, page.Groups.Select(Function(g) g.Id).ToArray())
            Assert.True(ctx.Live.DraftPending)
            Dim toggle As KitCommand = LivePage.AirToggle(ctx)
            Assert.False(toggle.CanRun(New CommandContext(Nothing, Nothing, Nothing)))
        End Sub

        <Fact>
        Public Async Function BroadcastCreateDialog_refusal_keeps_dialog_refused_and_success_invokes_created() As Task
            Dim refusedCtx As New ManagerPageContext With {
                .IsFixture = True,
                .BroadcastLanOnlyDefault = Function() True,
                .BroadcastCreateRunAsync = Function(req, st, ct)
                                               Return Task.FromResult(New BroadcastCreateOutcome With {
                                                   .Ok = False,
                                                   .Refusal = "port 8090 unavailable"
                                               })
                                           End Function
            }
            Dim created As WorkerBroadcast = Nothing
            Dim dlg As EditorDialog = BroadcastCreateDialog.Create(refusedCtx, "D:\Media\Clip.mp4",
                                                                   Sub(b) created = b,
                                                                   isFolderOverride:=False,
                                                                   lanOnlyOverride:=True)
            Dim refused As DraftResult = Await dlg.Save(dlg.Draft, CancellationToken.None)
            Assert.False(refused.IsApplied)
            Assert.Equal("port 8090 unavailable", refused.Issues(0).Message)
            Assert.Null(created)

            Dim sample As New WorkerBroadcast With {.Id = "bc-new", .Title = "Clip", .Kind = "file", .Token = "12345678"}
            Dim okCtx As New ManagerPageContext With {
                .IsFixture = True,
                .BroadcastLanOnlyDefault = Function() True,
                .BroadcastCreateRunAsync = Function(req, st, ct)
                                               Return Task.FromResult(New BroadcastCreateOutcome With {.Ok = True, .Broadcast = sample})
                                           End Function
            }
            Dim okDlg As EditorDialog = BroadcastCreateDialog.Create(okCtx, "D:\Media\Clip.mp4",
                                                                     Sub(b) created = b,
                                                                     isFolderOverride:=False,
                                                                     lanOnlyOverride:=True)
            Dim applied As DraftResult = Await okDlg.Save(okDlg.Draft, CancellationToken.None)
            Assert.True(applied.IsApplied)
            Assert.Same(sample, created)
        End Function

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub Live_source_sound_defaults_to_system_for_screen_and_controls_gain_visibility()
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page As SettingsPage = DirectCast(LivePage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim sourceGroup As SettingGroup = page.Groups.First(Function(g) g.Id = "source")

            Dim sourceKind As ChoiceSetting = DirectCast(sourceGroup.Rows.First(Function(r) r.Id = "source_kind"), ChoiceSetting)
            Dim sourceSound As ChoiceSetting = DirectCast(sourceGroup.Rows.First(Function(r) r.Id = "source_sound"), ChoiceSetting)
            Dim sourceGain As SliderSetting = DirectCast(sourceGroup.Rows.First(Function(r) r.Id = "source_gain"), SliderSetting)
            Dim sourceBitrate As NumberSetting = DirectCast(sourceGroup.Rows.First(Function(r) r.Id = "source_bitrate"), NumberSetting)

            Assert.Equal(ChoiceStyle.Radio, sourceSound.Style)
            Dim choices As ChoiceItem() = sourceSound.Choices.Invoke()
            Assert.Equal(New String() {"system", "microphone", "none"}, choices.Select(Function(c) c.Id).ToArray())
            Assert.Equal(New String() {"source_sound_system", "source_sound_microphone", "source_sound_none"},
                         choices.Select(Function(c) c.AutomationId).ToArray())

            ' Screen defaults to System audio: bitrate visible, microphone gain hidden.
            sourceKind.Write.Invoke("screen")
            Assert.True(sourceSound.VisibleWhen.Invoke())
            Assert.Equal("system", sourceSound.Read.Invoke())
            Assert.True(sourceBitrate.VisibleWhen.Invoke())
            Assert.False(sourceGain.VisibleWhen.Invoke())

            ' Switching screen sound to Microphone shows microphone gain.
            sourceSound.Write.Invoke("microphone")
            Assert.True(sourceGain.VisibleWhen.Invoke())
            Assert.True(sourceBitrate.VisibleWhen.Invoke())

            ' Switching screen sound to No sound hides both gain and bitrate.
            sourceSound.Write.Invoke("none")
            Assert.False(sourceGain.VisibleWhen.Invoke())
            Assert.False(sourceBitrate.VisibleWhen.Invoke())

            ' Camera defaults to Microphone with gain visible.
            sourceKind.Write.Invoke("camera")
            Assert.True(sourceSound.VisibleWhen.Invoke())
            Assert.Equal("microphone", sourceSound.Read.Invoke())
            Assert.True(sourceGain.VisibleWhen.Invoke())
        End Sub

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub Live_air_group_shows_upload_rate_after_listeners_in_plain_units()
            Dim savedLang As String = Localization.CurrentCode
            Dim savedCulture As System.Globalization.CultureInfo = System.Globalization.CultureInfo.CurrentCulture
            Try
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture
                Localization.CurrentCode = "en"

                Dim idleCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                Dim idlePage As SettingsPage = DirectCast(LivePage.Node(idleCtx).Content.Invoke(), SettingsPage)
                Dim idleAir As SettingGroup = idlePage.Groups.First(Function(g) g.Id = "air")
                Dim rowIds As String() = idleAir.Rows.Select(Function(r) r.Id).ToArray()
                Assert.Equal(New String() {"air_own_devices", "air_state", "air_server", "air_source", "air_time", "air_listeners", "air_upload_rate", "air_level", "air_last"}, rowIds)
                Dim idleRate As InfoSetting = DirectCast(idleAir.Rows.First(Function(r) r.Id = "air_upload_rate"), InfoSetting)
                Assert.Equal("Upload rate", idleRate.Caption)
                Assert.Equal("0 B/s", idleRate.Value.Invoke())

                Dim onAirCtx As ManagerPageContext = ManagerFixture.Context("expanded", "sharing")
                Dim onAirPage As SettingsPage = DirectCast(LivePage.Node(onAirCtx).Content.Invoke(), SettingsPage)
                Dim onAirGroup As SettingGroup = onAirPage.Groups.First(Function(g) g.Id = "air")
                Dim onAirRate As InfoSetting = DirectCast(onAirGroup.Rows.First(Function(r) r.Id = "air_upload_rate"), InfoSetting)
                Assert.Equal("256.0 KB/s", onAirRate.Value.Invoke())

                Assert.False(idlePage.ShowRowCounts)
                Assert.False(onAirPage.ShowRowCounts)
                Dim idleState As StateSetting = DirectCast(idleAir.Rows.First(Function(r) r.Id = "air_state"), StateSetting)
                Assert.True(String.IsNullOrEmpty(idleState.Description))
                Assert.Contains("starts only by your command on this page", idleState.Text.Invoke())
                Dim onAirState As StateSetting = DirectCast(onAirGroup.Rows.First(Function(r) r.Id = "air_state"), StateSetting)
                Assert.True(String.IsNullOrEmpty(onAirState.Description))
                Assert.DoesNotContain("starts only by your command on this page", onAirState.Text.Invoke())
            Finally
                System.Globalization.CultureInfo.CurrentCulture = savedCulture
                Localization.CurrentCode = savedLang
            End Try
        End Sub

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub Live_cast_is_enabled_for_third_party_account_broadcasts_and_broadcast_picker_declares_columns()
            Dim idleCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim idlePage As SettingsPage = DirectCast(LivePage.Node(idleCtx).Content.Invoke(), SettingsPage)
            Dim idleHandover As SettingGroup = idlePage.Groups.First(Function(g) g.Id = "handover")
            Assert.False(idleHandover.OpenWhen.Invoke().HasValue)
            Dim idleCastRow As ActionSetting = DirectCast(idleHandover.Rows.First(Function(r) r.Id = "handover_cast"), ActionSetting)
            Dim cmdCtx As New CommandContext(Nothing, Nothing, Nothing)
            Assert.False(idleCastRow.Commands(0).CanRun.Invoke(cmdCtx))
            Assert.False(String.IsNullOrWhiteSpace(idleCastRow.Commands(0).DisabledReason.Invoke(cmdCtx)))

            Dim acctBroadcasts As New System.Collections.Generic.List(Of ExchangeBroadcastRecord) From {
                New ExchangeBroadcastRecord("{""broadcastId"":""bc-mark"",""deviceId"":""dev-mark"",""mode"":""AUDIO_ONLY"",""title"":""Radio""}",
                                            "bc-mark", "dev-mark", "AUDIO_ONLY", "Radio")
            }
            Dim session As LiveSessionState = LiveSessionState.ForTest()
            Dim air As LiveOnAirState = LiveOnAirState.ForTest()
            idleCtx.Live = New LiveBroadcastPageModel(
                session, air, idleCtx.LiveSources,
                readState:=Function() Nothing,
                readCanRotate:=Function() False,
                readHasAgent:=Function() True,
                readAccountBroadcasts:=Function() acctBroadcasts) With {.AttachLiveEvents = False}
            Dim acctPage As SettingsPage = DirectCast(LivePage.Node(idleCtx).Content.Invoke(), SettingsPage)
            Dim acctHandover As SettingGroup = acctPage.Groups.First(Function(g) g.Id = "handover")
            Assert.Equal(True, acctHandover.OpenWhen.Invoke())
            Dim acctCastRow As ActionSetting = DirectCast(acctHandover.Rows.First(Function(r) r.Id = "handover_cast"), ActionSetting)
            Assert.True(acctCastRow.Commands(0).CanRun.Invoke(cmdCtx))

            Dim picker As PickerDialog = LivePageSource.BroadcastPicker(New LiveCastTarget() {
                New LiveCastTarget With {.BroadcastId = "bc-mark", .DeviceId = "dev-mark", .DeviceName = "MARK", .Title = "Radio", .Mode = "AUDIO_ONLY"}
            })
            Assert.Equal("live_cast_broadcast_pick", picker.Id)
            Dim listSpec As ListSpec(Of LiveCastTarget) = DirectCast(picker.Candidates, ListSpec(Of LiveCastTarget))
            Assert.Equal(New String() {"title", "device", "program", "kind"}, listSpec.Columns.Select(Function(col) col.Id).ToArray())
            Dim castPicker As PickerDialog = LivePageSource.CastPicker(Array.Empty(Of ExchangeDeviceRecord)())
            Dim castSpec As ListSpec(Of ExchangeDeviceRecord) = DirectCast(castPicker.Candidates, ListSpec(Of ExchangeDeviceRecord))
            Assert.Equal(New String() {"device", "program"}, castSpec.Columns.Select(Function(col) col.Id).ToArray())
        End Sub

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub Live_page_shows_own_devices_first_and_folds_handover_under_other_people_on_air()
            Dim savedLang As String = Localization.CurrentCode
            Try
                Localization.CurrentCode = "en"
                Dim idleCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                Dim idlePage As SettingsPage = DirectCast(LivePage.Node(idleCtx).Content.Invoke(), SettingsPage)
                Dim idleAir As SettingGroup = idlePage.Groups.First(Function(g) g.Id = "air")
                Dim idleOwn As InfoSetting = DirectCast(idleAir.Rows(0), InfoSetting)
                Assert.Equal("air_own_devices", idleOwn.Id)
                Assert.True(idleOwn.VisibleWhen.Invoke())
                Assert.Equal("Your devices see the broadcast by themselves: open StreamsPlayer or FMS on them.", idleOwn.Value.Invoke())
                Assert.Equal(Tone.Info, idleOwn.Tone.Invoke())

                Dim onAirCtx As ManagerPageContext = ManagerFixture.Context("expanded", "sharing")
                Dim onAirPage As SettingsPage = DirectCast(LivePage.Node(onAirCtx).Content.Invoke(), SettingsPage)
                Dim onAirGroup As SettingGroup = onAirPage.Groups.First(Function(g) g.Id = "air")
                Dim onAirOwn As InfoSetting = DirectCast(onAirGroup.Rows(0), InfoSetting)
                Assert.Equal("air_own_devices", onAirOwn.Id)
                Assert.True(onAirOwn.VisibleWhen.Invoke())
                Assert.Equal("Your devices see it now: open StreamsPlayer or FMS on them", onAirOwn.Value.Invoke())
                Assert.Equal(Tone.Ok, onAirOwn.Tone.Invoke())

                Dim onAirHandover As SettingGroup = onAirPage.Groups.First(Function(g) g.Id = "handover")
                Assert.Equal("Give it to other people", onAirHandover.Caption)
                Assert.False(onAirHandover.InitiallyOpen)
                Assert.Equal(False, onAirHandover.OpenWhen.Invoke())

                onAirCtx.Live.Session.CastReceiverId = "dev-phone"
                Assert.Equal(True, onAirHandover.OpenWhen.Invoke())

                onAirCtx.Live.Session.ExchangeNote = "Exchange refused."
                Assert.False(onAirOwn.VisibleWhen.Invoke())

                Dim noAgentSession As LiveSessionState = LiveSessionState.ForTest()
                Dim noAgentAir As LiveOnAirState = LiveOnAirState.ForTest()
                onAirCtx.Live = New LiveBroadcastPageModel(
                    noAgentSession, noAgentAir, onAirCtx.LiveSources,
                    readState:=Function() Nothing,
                    readCanRotate:=Function() False,
                    readHasAgent:=Function() False) With {.AttachLiveEvents = False}
                Dim noAgentPage As SettingsPage = DirectCast(LivePage.Node(onAirCtx).Content.Invoke(), SettingsPage)
                Dim noAgentOwn As InfoSetting = DirectCast(noAgentPage.Groups.First(Function(g) g.Id = "air").Rows(0), InfoSetting)
                Assert.False(noAgentOwn.VisibleWhen.Invoke())

                Localization.CurrentCode = "ru"
                Dim ruOnAirCtx As ManagerPageContext = ManagerFixture.Context("expanded", "sharing")
                Dim ruOnAirPage As SettingsPage = DirectCast(LivePage.Node(ruOnAirCtx).Content.Invoke(), SettingsPage)
                Dim ruOnAirOwn As InfoSetting = DirectCast(ruOnAirPage.Groups.First(Function(g) g.Id = "air").Rows(0), InfoSetting)
                Assert.Equal("Ваши устройства уже видят трансляцию: откройте на них StreamsPlayer или FMS", ruOnAirOwn.Value.Invoke())
                Dim ruHandover As SettingGroup = ruOnAirPage.Groups.First(Function(g) g.Id = "handover")
                Assert.Equal("Передать другим людям", ruHandover.Caption)
            Finally
                Localization.CurrentCode = savedLang
            End Try
        End Sub

        <Fact> <Trait("Kind", "UiModel")>
        Public Sub Live_page_requires_explicit_source_choice_shows_it_in_air_and_asks_with_cancel_default()
            Dim savedLang As String = Localization.CurrentCode
            Try
                Localization.CurrentCode = "en"
                Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
                Dim page As SettingsPage = DirectCast(LivePage.Node(ctx).Content.Invoke(), SettingsPage)
                Dim airGroup As SettingGroup = page.Groups.First(Function(g) g.Id = "air")
                Dim sourceGroup As SettingGroup = page.Groups.First(Function(g) g.Id = "source")

                Dim airSource As InfoSetting = DirectCast(airGroup.Rows.First(Function(r) r.Id = "air_source"), InfoSetting)
                Dim sourceKind As ChoiceSetting = DirectCast(sourceGroup.Rows.First(Function(r) r.Id = "source_kind"), ChoiceSetting)

                Assert.False(ctx.Live.SourceChosen)
                Assert.False(ctx.Live.HasMicrophoneSound)
                Assert.Null(sourceKind.Read.Invoke())
                Assert.Equal("Not chosen", airSource.Value.Invoke())
                Assert.Equal(Tone.Warning, airSource.Tone.Invoke())

                Dim choices As ChoiceItem() = sourceKind.Choices.Invoke()
                Assert.Equal(New String() {"screen", "system", "camera", "microphone"}, choices.Select(Function(c) c.Id).ToArray())

                Dim q As QuestionDialog = LivePage.ChooseSourceQuestion()
                Assert.Equal("live_choose_source", q.Id)
                Assert.True(q.Answers.Single(Function(a) a.Id = "cancel").IsDefault)
                Assert.Equal(New String() {"cancel", "screen", "system", "camera", "microphone"}, q.Answers.Select(Function(a) a.Id).ToArray())

                sourceKind.Write.Invoke("screen")
                Assert.True(ctx.Live.SourceChosen)
                Assert.Equal("screen", sourceKind.Read.Invoke())
                Assert.Equal("Screen", airSource.Value.Invoke())
                Assert.Equal(Tone.Neutral, airSource.Tone.Invoke())
            Finally
                Localization.CurrentCode = savedLang
            End Try
        End Sub

    End Class

End Namespace
