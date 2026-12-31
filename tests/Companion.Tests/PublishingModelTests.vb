Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-B1 of ticket FMSWIN-0393 (child FMSWIN-0402): the publishing page model and the link password generator that the
''' producer partial of the settings window and the outside-access window stopped owning. Nothing here opens a window, starts an agent or
''' touches the network; a generated password is never put in a failure message or written to the output.</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "Unit")>
Public Class PublishingModelTests

    ' --- LinkPasswordGenerator --------------------------------------------------------------------------------------

    <Fact>
    Public Sub Generate_returns_sixteen_characters_of_the_old_alphabet_and_no_base64_padding()
        For i As Integer = 0 To 199
            Dim text As String = LinkPasswordGenerator.Generate()
            Assert.True(text.Length = 16, "length is not 16")
            Assert.True(Regex.IsMatch(text, "^[A-Za-z0-9xy]{16}$"), "a character outside [A-Za-z0-9xy]")
            Assert.False(text.Contains("+"c) OrElse text.Contains("/"c) OrElse text.Contains("="c), "a Base64 symbol is left")
        Next
    End Sub

    <Fact>
    Public Sub Generate_gives_a_different_text_on_every_call()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For i As Integer = 0 To 49
            Assert.True(seen.Add(LinkPasswordGenerator.Generate()), "two calls returned the same text")
        Next
    End Sub

    ' --- the one-shot outside folder -------------------------------------------------------------------------------

    <Fact>
    Public Sub TakeOutsideFolder_returns_the_requested_name_once_and_Nothing_the_second_time()
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        Assert.Null(model.TakeOutsideFolder())
        model.RequestOutsideFolder("Photos")
        Assert.Equal("Photos", model.TakeOutsideFolder())
        Assert.Null(model.TakeOutsideFolder())
    End Sub

    <Fact>
    Public Sub A_second_request_replaces_the_first_one()
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        model.RequestOutsideFolder("Photos")
        model.RequestOutsideFolder("Videos")
        Assert.Equal("Videos", model.TakeOutsideFolder())
        Assert.Null(model.TakeOutsideFolder())
    End Sub

    ' --- the state line (FMSWIN-0779) -------------------------------------------------------------------------------

    <Fact>
    Public Sub A_choice_the_producer_has_not_answered_yet_is_a_wait_with_words()
        Dim snapshot As New ExchangePublishSnapshot(False, False, ExchangePublishBlock.Off, True, Array.Empty(Of ExchangePublishRow)(), "")
        Dim m As ExchangePublishModel = ExchangePublishModel.Build(configured:=True, online:=True, publish:=True, thirdParty:=False, snapshot:=snapshot)
        Assert.Equal(ExchangePublishPhase.Applying, m.Phase)
        Assert.Equal(ExchangePublishText.StateApplying(), m.StateLine)
        Assert.True(m.PublishChecked)
        Assert.False(m.ShowShares)
        Assert.False(m.ShowEndpoint)
    End Sub

    <Fact>
    Public Sub Every_state_of_a_switched_on_publication_has_a_line()
        For Each block As ExchangePublishBlock In [Enum].GetValues(Of ExchangePublishBlock)()
            For Each online As Boolean In {True, False}
                Dim snapshot As New ExchangePublishSnapshot(True, False, block, online, Array.Empty(Of ExchangePublishRow)(), "")
                Dim m As ExchangePublishModel = ExchangePublishModel.Build(True, online, True, False, snapshot)
                Assert.False(String.IsNullOrWhiteSpace(m.StateLine), block.ToString() & " online=" & online.ToString())
                Assert.NotEqual(ExchangePublishPhase.Off, m.Phase)
            Next
        Next
    End Sub

    <Theory>
    <InlineData(False, True)>
    <InlineData(True, False)>
    Public Sub Without_an_account_or_with_the_choice_off_the_phase_is_off(configured As Boolean, publish As Boolean)
        Dim m As ExchangePublishModel = ExchangePublishModel.Build(configured, True, publish, False, ExchangePublishSnapshot.Empty)
        Assert.Equal(ExchangePublishPhase.Off, m.Phase)
        Assert.Equal("", m.StateLine)
        Assert.False(m.PublishChecked)
        Assert.True(m.ShowPublishToggle)
        Assert.False(m.ShowPersonalSummary)
    End Sub

    <Fact>
    Public Sub Personal_mode_hides_manual_toggle_and_names_open_entries_even_when_strict_publish_is_off()
        Dim rows As New List(Of ExchangePublishRow) From {
            New ExchangePublishRow("C", ExchangePublishState.Published, ExchangeRefusal.Unknown, False)
        }
        Dim snapshot As New ExchangePublishSnapshot(False, False, ExchangePublishBlock.None, True, rows, "")
        Dim m As ExchangePublishModel = ExchangePublishModel.Build(configured:=True, online:=True, publish:=False, thirdParty:=False,
                                                                   snapshot:=snapshot, personalActive:=True, personalOpenNames:=New String() {"C"})
        Assert.True(m.ShowGroup)
        Assert.False(m.ShowPublishToggle)
        Assert.True(m.ShowPersonalSummary)
        Assert.True(m.PublishChecked)
        Assert.Equal(ExchangePublishPhase.Published, m.Phase)
        Assert.Equal(ExchangePublishText.StatePersonalOpen(New String() {"C"}), m.StateLine)
        Assert.Equal(New String() {"C"}, m.PersonalOpenNames.ToArray())
        Assert.False(m.ShowThirdParty)

        Dim emptyOpen As ExchangePublishModel = ExchangePublishModel.Build(
            configured:=True, online:=True, publish:=False, thirdParty:=False,
            snapshot:=New ExchangePublishSnapshot(False, False, ExchangePublishBlock.None, True, Array.Empty(Of ExchangePublishRow)(), ""),
            personalActive:=True, personalOpenNames:=Array.Empty(Of String)())
        Assert.Equal(ExchangePublishPhase.Published, emptyOpen.Phase)
        Assert.Equal(ExchangePublishText.StatePersonalNone(), emptyOpen.StateLine)

        Dim applying As ExchangePublishModel = ExchangePublishModel.Build(
            configured:=True, online:=True, publish:=False, thirdParty:=False,
            snapshot:=ExchangePublishSnapshot.Empty, personalActive:=True, personalOpenNames:=New String() {"C"})
        Assert.Equal(ExchangePublishPhase.Applying, applying.Phase)
        Assert.Equal(ExchangePublishText.StateApplying(), applying.StateLine)

        Dim offline As ExchangePublishModel = ExchangePublishModel.Build(
            configured:=True, online:=False, publish:=False, thirdParty:=False,
            snapshot:=snapshot, personalActive:=True, personalOpenNames:=New String() {"C"})
        Assert.Equal(ExchangePublishPhase.Blocked, offline.Phase)
        Assert.Equal(ExchangePublishText.StateNotConnected(), offline.StateLine)
    End Sub

    ' --- PublishedShares --------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Published_keeps_only_the_rows_the_server_has()
        Dim rows As New List(Of ExchangePublishRow) From {
            New ExchangePublishRow("a", ExchangePublishState.Published, ExchangeRefusal.Unknown, True),
            New ExchangePublishRow("b", ExchangePublishState.Pending, ExchangeRefusal.Unknown, False),
            New ExchangePublishRow("c", ExchangePublishState.Refused, ExchangeRefusal.Capacity, False),
            New ExchangePublishRow("d", ExchangePublishState.Published, ExchangeRefusal.Unknown, False)
        }
        Dim snapshot As New ExchangePublishSnapshot(True, False, ExchangePublishBlock.None, True, rows, "")
        Dim published As IReadOnlyList(Of ExchangePublishRow) = ExchangePublishingPageModel.Published(snapshot)
        Assert.Equal(New String() {"a", "d"}, published.Select(Function(r) r.Name).ToArray())
        Assert.Empty(ExchangePublishingPageModel.Published(ExchangePublishSnapshot.Empty))
        Assert.Empty(ExchangePublishingPageModel.Published(Nothing))
    End Sub

    <Fact>
    Public Sub Linkable_excludes_external_disk_roots_while_Published_keeps_them()
        Dim rows As New List(Of ExchangePublishRow) From {
            New ExchangePublishRow("a", ExchangePublishState.Published, ExchangeRefusal.Unknown, True, externalRoot:=False),
            New ExchangePublishRow("disk", ExchangePublishState.Published, ExchangeRefusal.Unknown, False, externalRoot:=True),
            New ExchangePublishRow("b", ExchangePublishState.Pending, ExchangeRefusal.Unknown, False, externalRoot:=False)
        }
        Dim snapshot As New ExchangePublishSnapshot(True, False, ExchangePublishBlock.None, True, rows, "")
        Assert.Equal(New String() {"a", "disk"}, ExchangePublishingPageModel.Published(snapshot).Select(Function(r) r.Name).ToArray())
        Assert.Equal(New String() {"a"}, ExchangePublishingPageModel.Linkable(snapshot).Select(Function(r) r.Name).ToArray())
        Assert.Empty(ExchangePublishingPageModel.Linkable(ExchangePublishSnapshot.Empty))
        Assert.Empty(ExchangePublishingPageModel.Linkable(Nothing))
    End Sub

    ' --- no agent: the dormant state -------------------------------------------------------------------------------

    <Fact>
    Public Sub Without_an_agent_nothing_is_shown_and_nothing_is_read_from_a_producer()
        Dim copies As Integer = 0
        Dim sink As Func(Of String, Boolean) = Function(text As String) As Boolean
                                                   copies += 1
                                                   Return True
                                               End Function
        Dim model As New ExchangePublishingPageModel(Function() Nothing, sink)
        Assert.False(model.Model().ShowGroup)
        Assert.Empty(model.Shares())
        Assert.Empty(model.PublishedShares())
        Assert.Null(model.RowFor("Photos"))
        Assert.False(model.PublishShares())
        Assert.False(model.ThirdPartyPort())
        Assert.Equal("", model.Endpoint())
        Assert.False(model.CopyEndpoint())
        Assert.Equal(0, copies)
        Assert.Null(model.Publisher)
        Assert.False(model.Busy)
    End Sub

    <Fact>
    Public Sub Subscribe_without_an_agent_hooks_nothing_and_may_be_disposed_twice()
        Dim calls As Integer = 0
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        Dim subscription As IDisposable = model.Subscribe(Sub() calls += 1)
        Assert.False(model.Model().ShowGroup)   ' a read with a subscription open re-hooks to the (absent) agent
        subscription.Dispose()
        subscription.Dispose()
        Assert.Equal(0, calls)
    End Sub

    <Fact>
    Public Async Function The_choices_and_the_apply_do_nothing_without_a_producer() As Task
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        Await model.SetPublishSharesAsync(True, CancellationToken.None)
        Await model.SetThirdPartyPortAsync(True, CancellationToken.None)
        Assert.Equal("", Await model.ApplyNowAsync(CancellationToken.None))
        Assert.Equal("", Await model.LinkActAsync(ExchangePublishingPageModel.LinkAct.Remove, "Photos", CancellationToken.None))
        Assert.False(model.PublishShares())
        Assert.False(model.Busy)
    End Function

    ' --- the links and the gate ------------------------------------------------------------------------------------

    <Fact>
    Public Async Function A_new_link_and_a_rotation_ask_the_gate_and_a_removal_does_not() As Task
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        ' gate closed: nothing is made, whatever the producer says
        Dim closedCreate As ExchangeLinkResult = Await model.CreateLinkAsync("Photos", "", CancellationToken.None)
        Assert.Equal(ExchangeLinkOutcome.Failed, closedCreate.Outcome)
        Dim closedRotate As ExchangeLinkResult = Await model.LinkActResultAsync(ExchangePublishingPageModel.LinkAct.Rotate, "Photos", CancellationToken.None)
        Assert.Equal(ExchangeLinkOutcome.Failed, closedRotate.Outcome)
        ' removing is never behind the gate: it reaches the (absent) producer
        Dim remove As ExchangeLinkResult = Await model.LinkActResultAsync(ExchangePublishingPageModel.LinkAct.Remove, "Photos", CancellationToken.None)
        Assert.Equal(ExchangeLinkOutcome.NotConnected, remove.Outcome)
        Using OutwardAccessFeatures.ForFlow(True)
            Dim openCreate As ExchangeLinkResult = Await model.CreateLinkAsync("Photos", "", CancellationToken.None)
            Assert.Equal(ExchangeLinkOutcome.NotConnected, openCreate.Outcome)
            Dim openRotate As ExchangeLinkResult = Await model.LinkActResultAsync(ExchangePublishingPageModel.LinkAct.Rotate, "Photos", CancellationToken.None)
            Assert.Equal(ExchangeLinkOutcome.NotConnected, openRotate.Outcome)
        End Using
    End Function

    <Fact>
    Public Sub LinkActText_is_the_sentence_of_the_old_status_line()
        Dim done As New ExchangeLinkResult(ExchangeLinkOutcome.Done, ExchangeRefusal.Unknown)
        Assert.Equal(ExchangePublishText.LinkRotated("Photos"), ExchangePublishingPageModel.LinkActText(ExchangePublishingPageModel.LinkAct.Rotate, "Photos", done))
        Assert.Equal(ExchangePublishText.LinkRemoved("Photos"), ExchangePublishingPageModel.LinkActText(ExchangePublishingPageModel.LinkAct.Remove, "Photos", done))
        Dim failed As New ExchangeLinkResult(ExchangeLinkOutcome.NotConnected, ExchangeRefusal.Unknown)
        Assert.Equal(ExchangePublishText.LinkFailure(failed), ExchangePublishingPageModel.LinkActText(ExchangePublishingPageModel.LinkAct.Remove, "Photos", failed))
    End Sub

    ' --- the class is plain ---------------------------------------------------------------------------------------

    <Theory>
    <InlineData("Core\ExchangePublishingPageModel.vb")>
    <InlineData("Core\LinkPasswordGenerator.vb")>
    Public Sub The_new_classes_name_no_window_type(relative As String)
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(relative))
        Assert.DoesNotContain("System.Windows", code)
        Assert.DoesNotContain("Clipboard", code)
    End Sub

    <Fact>
    Public Sub The_outside_access_window_makes_its_password_through_the_generator()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Ui\Dialogs\LinkDialogs.vb"))
        Assert.Contains("LinkPasswordGenerator.Generate()", code)
        Assert.DoesNotContain("RandomNumberGenerator", code)
    End Sub

End Class
