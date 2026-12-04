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

    End Class

End Namespace
