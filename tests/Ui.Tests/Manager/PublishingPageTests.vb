Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Targeted model and command checks for page <c>exchange-publishing</c> and <see cref="LinkDialogs"/>
''' (ticket FMSWIN-0468, spec 13 slices 13-F and 13-G).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class PublishingPageTests

    <Fact>
    Public Sub Node_is_registered_in_share_main_and_available_only_when_configured_with_sharing_and_server_on()
        Using SceneLanguage.Apply("ru")
            Dim readyCtx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Assert.True(ManagerUiCatalog.HasShareMainPage(readyCtx, "exchange-publishing"))
            Assert.Equal(PartState.Ready, PublishingPage.Node(readyCtx).Availability.Invoke().State)

            Dim offCtx As ManagerPageContext = ManagerFixture.Context("off", "sharing")
            Assert.Equal(PartState.Absent, PublishingPage.Node(offCtx).Availability.Invoke().State)

            Dim gateOffCtx As ManagerPageContext = ManagerFixture.Context("gate-off", "sharing")
            Assert.Equal(PartState.Absent, PublishingPage.Node(gateOffCtx).Availability.Invoke().State)
        End Using
    End Sub

    <Fact>
    Public Sub Publishing_toggles_write_through_to_model_and_endpoint_copy_notifies()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim copied As String = Nothing
            Dim fixture As New ExchangePublishingFixture With {
                .Configured = True,
                .Online = True,
                .Publish = True,
                .ThirdParty = True,
                .Snapshot = New ExchangePublishSnapshot(True, True, ExchangePublishBlock.None, True,
                                                        Array.Empty(Of ExchangePublishRow)(), "exchange.example.net:22443")
            }
            ctx.CreatePublishingModel = Function() ExchangePublishingPageModel.ForFixture(fixture, Function(s)
                                                                                                       copied = s
                                                                                                       Return True
                                                                                                   End Function)

            Dim page = DirectCast(PublishingPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim pubGroup = page.Groups.Single(Function(g) g.Id = "publishing")

            Dim publishRow = DirectCast(pubGroup.Rows.Single(Function(r) r.Id = "px-publish"), BoolSetting)
            Assert.True(publishRow.Read.Invoke())
            publishRow.Write.Invoke(False)
            Assert.False(publishRow.Read.Invoke())
            publishRow.Write.Invoke(True)
            Assert.True(publishRow.Read.Invoke())

            Dim thirdRow = DirectCast(pubGroup.Rows.Single(Function(r) r.Id = "px-third"), BoolSetting)
            Assert.True(thirdRow.Read.Invoke())
            thirdRow.Write.Invoke(False)
            Assert.False(thirdRow.Read.Invoke())

            Dim endpointRow = DirectCast(pubGroup.Rows.Single(Function(r) r.Id = "px-endpoint"), InfoSetting)
            Dim session As New FixtureSession()
            endpointRow.Command.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)).GetAwaiter().GetResult()
            Assert.Equal("exchange.example.net:22443", copied)
            Assert.Single(session.Notices)
        End Using
    End Sub

    ''' <summary>FMSWIN-0779: the choice is on and the producer still holds the snapshot of "off"; the state row used to
    ''' ask the kit for a fault without a reason, which ended the program.</summary>
    <Fact>
    Public Sub State_row_waits_while_the_choice_is_applied_and_never_gives_an_empty_reason()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim fixture As New ExchangePublishingFixture With {
                .Configured = True, .Online = True, .Publish = False, .Snapshot = ExchangePublishSnapshot.Empty}
            ctx.CreatePublishingModel = Function() ExchangePublishingPageModel.ForFixture(fixture, Function(s) True)
            Dim page = DirectCast(PublishingPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim rows = page.Groups.Single(Function(g) g.Id = "publishing").Rows
            Dim state = DirectCast(rows.Single(Function(r) r.Id = "px-state"), StateSetting)
            Assert.Equal(PartState.Off, state.State.Invoke().State)

            DirectCast(rows.Single(Function(r) r.Id = "px-publish"), BoolSetting).Write.Invoke(True)
            Assert.True(state.VisibleWhen.Invoke())
            Assert.Equal(PartState.Ready, state.State.Invoke().State)
            Assert.Equal("Публикуется..", state.Text.Invoke())
            Assert.Equal(Tone.Neutral, state.Tone.Invoke())
            Assert.True(state.Busy.Invoke())

            For Each block As ExchangePublishBlock In [Enum].GetValues(Of ExchangePublishBlock)()
                For Each online As Boolean In {True, False}
                    Dim snapshot As New ExchangePublishSnapshot(True, False, block, online, Array.Empty(Of ExchangePublishRow)(), "")
                    Dim m As ExchangePublishModel = ExchangePublishModel.Build(True, online, True, False, snapshot)
                    Dim answer As Availability = PublishingPage.PublishState(m)
                    Dim works As Boolean = online AndAlso (block = ExchangePublishBlock.None OrElse block = ExchangePublishBlock.Off)
                    Assert.Equal(If(works, PartState.Ready, PartState.Broken), answer.State)
                    If Not works Then Assert.Equal(m.StateLine, answer.Reason)
                Next
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Outside_link_commands_honour_the_outward_gate_while_removal_stays_available()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim page = DirectCast(PublishingPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim outside = page.Groups.Single(Function(g) g.Id = "outside")
            Dim listRow = DirectCast(outside.Rows.Single(Function(r) r.Id = "ou-links"), ListSetting)
            Dim cmds = listRow.List.Commands.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)

            Dim linked As New ExchangePublishRow("Photos", ExchangePublishState.Published, ExchangeRefusal.Unknown, hasLink:=True)
            Dim unlinked As New ExchangePublishRow("Family", ExchangePublishState.Published, ExchangeRefusal.Unknown, hasLink:=False)
            Dim linkedCtx As New CommandContext({"Photos"}, New Object() {linked}, New FixtureSession())
            Dim unlinkedCtx As New CommandContext({"Family"}, New Object() {unlinked}, New FixtureSession())

            ' Gate shut: creating/showing/saving/rotating report the gate reason; removing has no gate reason.
            For Each gatedId As String In {"px-link-create", "px-link-show", "px-link-save", "px-link-password", "px-link-new"}
                Assert.Equal(OutwardAccessFeatures.Reason(), cmds(gatedId).DisabledReason.Invoke(linkedCtx))
            Next
            Assert.Null(cmds("px-link-remove").DisabledReason)

            ' Selection predicates: create only on unlinked; the rest only on linked.
            Assert.True(cmds("px-link-create").CanRun.Invoke(unlinkedCtx))
            Assert.False(cmds("px-link-create").CanRun.Invoke(linkedCtx))
            For Each existingId As String In {"px-link-show", "px-link-save", "px-link-password", "px-link-new", "px-link-remove"}
                Assert.True(cmds(existingId).CanRun.Invoke(linkedCtx))
                Assert.False(cmds(existingId).CanRun.Invoke(unlinkedCtx))
            Next

            ' Gate open: gated commands clear their DisabledReason.
            Using OutwardAccessFeatures.ForFlow(True)
                For Each gatedId As String In {"px-link-create", "px-link-show", "px-link-save", "px-link-password", "px-link-new"}
                    Assert.Null(cmds(gatedId).DisabledReason.Invoke(linkedCtx))
                Next
            End Using
        End Using
    End Sub

    <Fact>
    Public Async Function Guests_group_lists_targets_and_invitations_and_gates_creation() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim page = DirectCast(PublishingPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim guests = page.Groups.Single(Function(g) g.Id = "guests")

            Dim targetRow = DirectCast(guests.Rows.Single(Function(r) r.Id = "gu-target"), ChoiceSetting)
            ' Gate shut: only broadcasts of this device are offered (2 in ManagerAccount fixture).
            Assert.Equal(2, targetRow.Choices.Invoke().Length)
            Using OutwardAccessFeatures.ForFlow(True)
                ' Gate open: 2 resources + 2 broadcasts of this device.
                Assert.Equal(4, targetRow.Choices.Invoke().Length)
            End Using

            Dim loginRow = DirectCast(guests.Rows.Single(Function(r) r.Id = "gu-login"), TextSetting)
            Dim grantCmd = guests.Commands.Single(Function(c) c.Id = "gu-grant")
            Dim emptyCmdCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), New FixtureSession())
            Assert.NotNull(grantCmd.DisabledReason.Invoke(emptyCmdCtx))

            targetRow.Read.Invoke()
            loginRow.Write.Invoke("guest1")
            Assert.Null(grantCmd.DisabledReason.Invoke(emptyCmdCtx))

            Dim invList = DirectCast(guests.Rows.Single(Function(r) r.Id = "gu-invitations"), ListSetting)
            Assert.True(invList.VisibleWhen.Invoke())
            Dim loaded = Await invList.List.CreateSource().LoadAsync(CancellationToken.None)
            Assert.Equal(3, loaded.Count)

            Dim inviteCmd = invList.List.Commands.Single(Function(c) c.Id = "gu-invite")
            Assert.Equal(OutwardAccessFeatures.Reason(), inviteCmd.DisabledReason.Invoke(emptyCmdCtx))
            Dim session As New FixtureSession()
            Await inviteCmd.Run.Invoke(New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
            Assert.Equal(OutwardAccessFeatures.Reason(), Assert.Single(session.Notices).Text)
        End Using
    End Function

    <Fact>
    Public Sub Link_dialogs_keep_secret_flags_and_toggle_password_field_with_generate()
        Using SceneLanguage.Apply("ru")
            Dim model As New ExchangePublishingPageModel(Function() Nothing)
            Dim generated As New StrongBox(Of String)()

            Dim createDlg As EditorDialog = LinkDialogs.Create(model, "Photos", hasLink:=False, generated)
            Dim main = Assert.Single(createDlg.Groups)
            Dim pwRow = main.Rows.Single(Function(r) r.Id = "lc-password")
            Assert.True(pwRow.VisibleWhen.Invoke())

            createDlg.Draft.SetPending("lc-generate", True)
            Assert.False(pwRow.VisibleWhen.Invoke())

            Dim genDlg As EditorDialog = LinkDialogs.Create(model, "Photos", hasLink:=True, generated, generateInitially:=True)
            Assert.False(genDlg.Groups(0).Rows.Single(Function(r) r.Id = "lc-password").VisibleWhen.Invoke())

            Dim pwHandOver As HandOverDialog = LinkDialogs.LinkPassword("Photos", Function() "SAMPLE-PW")
            Assert.True(pwHandOver.IsSecret)
            Assert.False(pwHandOver.ShowQr)

            Dim linkHandOver As HandOverDialog = LinkDialogs.Link(New LinkHandOver("FMSSFTP2:sample", "{}", Nothing, "Photos.fmscfg", False), "Photos")
            Assert.True(linkHandOver.IsSecret)
            Assert.True(linkHandOver.ShowQr)
            Assert.Equal("exchange-link", linkHandOver.HelpSurface)
        End Using
    End Sub

    <Fact>
    Public Async Function Save_link_file_and_show_guest_invitation_delegate_to_context_seams() As Task
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim savedFile As String = Nothing
            Dim shownCode As String = Nothing
            ctx.SaveLinkFile = Function(s, fileName, content)
                                   savedFile = fileName & ":" & content
                                   Return Task.FromResult("saved")
                               End Function
            ctx.ShowGuestInvitation = Function(s, code)
                                          shownCode = code
                                          Return Task.CompletedTask
                                      End Function

            Dim session As New FixtureSession()
            Assert.Equal("saved", Await ctx.SaveLinkFileAsync(session, "Photos.fmscfg", "{}"))
            Assert.Equal("Photos.fmscfg:{}", savedFile)

            Await ctx.ShowGuestInvitationAsync(session, "INV-CODE")
            Assert.Equal("INV-CODE", shownCode)
        End Using
    End Function

    <Fact>
    Public Sub Personal_mode_hides_publish_toggle_shows_open_list_and_change_list_command()
        Using SceneLanguage.Apply("ru")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing")
            Dim rows() As ExchangePublishRow = {
                New ExchangePublishRow("C", ExchangePublishState.Published, ExchangeRefusal.Unknown, hasLink:=False)}
            Dim fixture As New ExchangePublishingFixture With {
                .Configured = True,
                .Online = True,
                .Publish = False,
                .PersonalActive = True,
                .PersonalOpenNames = New String() {"C"},
                .Snapshot = New ExchangePublishSnapshot(False, False, ExchangePublishBlock.None, True, rows, "")}
            ctx.CreatePublishingModel = Function() ExchangePublishingPageModel.ForFixture(fixture, Function(s) True)

            Dim page = DirectCast(PublishingPage.Node(ctx).Content.Invoke(), SettingsPage)
            Dim pubGroup = page.Groups.Single(Function(g) g.Id = "publishing")
            Dim publishRow = DirectCast(pubGroup.Rows.Single(Function(r) r.Id = "px-publish"), BoolSetting)
            Dim stateRow = DirectCast(pubGroup.Rows.Single(Function(r) r.Id = "px-state"), StateSetting)
            Dim cmds = pubGroup.Commands.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)

            Assert.False(publishRow.VisibleWhen.Invoke())
            Assert.True(stateRow.VisibleWhen.Invoke())
            Assert.Equal(ExchangePublishText.StatePersonalOpen(New String() {"C"}), stateRow.Text.Invoke())
            Assert.Equal(Tone.Ok, stateRow.Tone.Invoke())
            Assert.False(cmds("px-publish-now").Visible.Invoke())
            Assert.True(cmds("px-change-offered").Visible.Invoke())
        End Using
    End Sub

End Class
