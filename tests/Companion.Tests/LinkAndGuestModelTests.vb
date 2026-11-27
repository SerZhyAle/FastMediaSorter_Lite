Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-B2 of ticket FMSWIN-0393 (child FMSWIN-0402): the link hand-over model and the guest grant model that
''' <c>Exchange_Link_Form</c>, <c>Folder_Outside_Access_Form</c>, the producer partial and <c>Exchange_Guest_Grant_Form</c> stopped owning.
''' Nothing here opens a window, starts an agent or touches the network; no link code or password is built, so none can reach the output.</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "Unit")>
Public Class LinkAndGuestModelTests

    ' --- SafeFileName -----------------------------------------------------------------------------------------------

    <Fact>
    Public Sub SafeFileName_turns_the_characters_windows_refuses_into_underscores()
        Assert.Equal("a_b_c", LinkHandOverModel.SafeFileName("a/b:c"))
        Assert.Equal("Holiday photos", LinkHandOverModel.SafeFileName("Holiday photos"))
    End Sub

    <Fact>
    Public Sub SafeFileName_of_an_empty_or_blank_name_is_share()
        Assert.Equal("share", LinkHandOverModel.SafeFileName(""))
        Assert.Equal("share", LinkHandOverModel.SafeFileName(Nothing))
        Assert.Equal("share", LinkHandOverModel.SafeFileName("   "))
    End Sub

    <Fact>
    Public Sub SafeFileName_of_only_refused_characters_keeps_one_underscore_each()
        Assert.Equal("___", LinkHandOverModel.SafeFileName("///"))
        Assert.Equal("_", LinkHandOverModel.SafeFileName("?"))
    End Sub

    <Fact>
    Public Sub SafeFileName_trims_the_ends()
        Assert.Equal("a b", LinkHandOverModel.SafeFileName("  a b  "))
    End Sub

    ' --- Build ------------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Build_without_a_publisher_is_Nothing()
        Assert.Null(LinkHandOverModel.Build(Nothing, Nothing, "Photos"))
        Assert.Null(LinkHandOverModel.Build(Nothing, Nothing, "Photos", requireCode:=False))
    End Sub

    <Fact>
    Public Sub Build_of_a_share_with_no_link_is_Nothing_when_a_code_is_required_and_an_empty_hand_over_otherwise()
        Dim publisher As New ExchangePublisher(New ExchangePublisherOptions())
        Assert.Null(LinkHandOverModel.Build(publisher, Nothing, "Photos"))

        Dim empty As LinkHandOver = LinkHandOverModel.Build(publisher, Nothing, "Photos", requireCode:=False)
        Assert.NotNull(empty)
        Assert.Equal("", empty.Code)
        Assert.Equal("", empty.FileContent)
        Assert.Null(empty.QrPng)
        Assert.Equal("Photos.fmscfg", empty.FileName)
        Assert.False(empty.FingerprintInvalid)
    End Sub

    <Fact>
    Public Sub A_hand_over_names_only_its_type_in_text()
        Dim handOver As New LinkHandOver("FMSSFTP2:secret", "{}", Nothing, "x.fmscfg", False)
        Assert.Equal("LinkHandOver", handOver.ToString())
        Assert.DoesNotContain("secret", handOver.ToString(), StringComparison.Ordinal)
    End Sub

    ' --- GuestGrantModel.Targets ------------------------------------------------------------------------------------

    Private Const OwnId As String = "dev-own"
    Private Const OtherId As String = "dev-other"

    Private Shared Function Snapshot() As ExchangeDirectorySnapshot
        Dim resources As New List(Of ExchangeResourceRecord)()
        resources.Add(Resource("r-other", OtherId, "Other photos"))
        resources.Add(Resource("r-1", OwnId, "Photos"))
        resources.Add(Resource("r-2", OwnId, "Videos"))
        Dim broadcasts As New List(Of ExchangeBroadcastRecord)()
        broadcasts.Add(Broadcast("b-other", OtherId, "Other live"))
        broadcasts.Add(Broadcast("b-1", OwnId, "Live"))
        Return New ExchangeDirectorySnapshot(1, New List(Of ExchangeDeviceRecord)(), resources, broadcasts)
    End Function

    Private Shared Function Resource(id As String, deviceId As String, name As String) As ExchangeResourceRecord
        Dim record As ExchangeResourceRecord = Nothing
        Dim json As String = "{""resourceId"":""" & id & """,""deviceId"":""" & deviceId & """,""name"":""" & name & """}"
        Assert.True(ExchangeRecordReader.TryReadResource(json, record), "a test resource record did not parse")
        Return record
    End Function

    Private Shared Function Broadcast(id As String, deviceId As String, title As String) As ExchangeBroadcastRecord
        Dim record As ExchangeBroadcastRecord = Nothing
        Dim json As String = "{""broadcastId"":""" & id & """,""deviceId"":""" & deviceId & """,""title"":""" & title & """}"
        Assert.True(ExchangeRecordReader.TryReadBroadcast(json, record), "a test broadcast record did not parse")
        Return record
    End Function

    <Fact>
    Public Sub Targets_with_the_gate_shut_lists_only_own_broadcasts()
        Dim list As IReadOnlyList(Of ChoiceTarget) = GuestGrantModel.Targets(Snapshot(), OwnId, False)
        Assert.Single(list)
        Assert.Equal("b-1", list(0).Id)
        Assert.Equal("Live", list(0).Caption)
        Assert.True(list(0).IsBroadcast)
    End Sub

    <Fact>
    Public Sub Targets_with_the_gate_open_lists_own_resources_first_then_own_broadcasts()
        Dim list As IReadOnlyList(Of ChoiceTarget) = GuestGrantModel.Targets(Snapshot(), OwnId, True)
        Assert.Equal(New String() {"r-1", "r-2", "b-1"}, list.Select(Function(t) t.Id).ToArray())
        Assert.Equal(New Boolean() {False, False, True}, list.Select(Function(t) t.IsBroadcast).ToArray())
        Assert.Equal(New String() {"Photos", "Videos", "Live"}, list.Select(Function(t) t.Caption).ToArray())
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Targets_never_lists_another_devices_resource_or_broadcast(gateOpen As Boolean)
        Dim list As IReadOnlyList(Of ChoiceTarget) = GuestGrantModel.Targets(Snapshot(), OwnId, gateOpen)
        Assert.DoesNotContain(list, Function(t) t.Id = "r-other" OrElse t.Id = "b-other")
    End Sub

    <Fact>
    Public Sub Targets_of_no_snapshot_is_empty()
        Assert.Empty(GuestGrantModel.Targets(Nothing, OwnId, True))
        Assert.Empty(GuestGrantModel.Targets(ExchangeDirectorySnapshot.Empty, OwnId, True))
    End Sub

    <Fact>
    Public Sub A_choice_target_draws_as_its_caption()
        Assert.Equal("Photos", New ChoiceTarget("r-1", "Photos", False).ToString())
    End Sub

    ' --- GuestGrantModel.SendAsync ----------------------------------------------------------------------------------

    <Fact>
    Public Async Function SendAsync_without_an_agent_answers_a_text_and_does_not_throw() As Task
        Dim text As String = Await GuestGrantModel.SendAsync(Nothing, "guest", New ChoiceTarget("r-1", "Photos", False), False, CancellationToken.None)
        Assert.NotNull(text)
    End Function

End Class
