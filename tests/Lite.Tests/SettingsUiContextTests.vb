#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

Public Class SettingsUiContextTests
    <Fact>
    Public Sub Merged_resources_page_preserves_both_group_states_and_sharing_focus()
        Dim state As New SettingsUiContext With {.LastPageId = "sharing"}
        state.Page("resources").Groups("basic") = False
        state.Page("sharing").Groups("basic") = True
        state.Page("sharing").AnchorId = "sharing/basic"
        state.Page("sharing").FocusId = "sftp_manager"
        state.Page("sharing").AnchorOffsetLogical = -10
        state.MergeSharingIntoResources()
        Assert.Equal("resources", state.LastPageId)
        Assert.False(state.Page("resources").Expanded("basic", True))
        Assert.True(state.Page("resources").Expanded("server", False))
        Assert.Equal("resources/server", state.Page("resources").AnchorId)
        Assert.Equal("sftp_manager", state.Page("resources").FocusId)
        Assert.Equal(-10, state.Page("resources").AnchorOffsetLogical)
        Assert.False(state.Pages.ContainsKey("sharing"))
        state.Page("resources").Groups("server") = False
        state.MergeSharingIntoResources()
        Assert.False(state.Page("resources").Expanded("server", True))
    End Sub

    <Fact>
    Public Sub Reordered_pages_and_independent_group_states_round_trip_without_captions()
        Dim state As New SettingsUiContext With {.LastPageId = "video"}
        state.Page("video").Groups("tracks") = True
        state.Page("video").Groups("advanced") = False
        state.Page("images").Groups("advanced") = True
        state.Page("video").AnchorId = "preferred_subtitle_language"
        state.Page("video").AnchorOffsetLogical = -12
        Dim invalid As Boolean
        Dim restored = SettingsUiContext.Read(state.ToJson(), invalid)
        Assert.False(invalid)
        Assert.Equal("video", restored.ResolvePage({"images", "general", "video"}))
        Assert.True(restored.Page("video").Expanded("tracks", False))
        Assert.False(restored.Page("video").Expanded("advanced", True))
        Assert.True(restored.Page("images").Expanded("advanced", False))
        Assert.Equal(-12, restored.Page("video").AnchorOffsetLogical)
        Assert.True(restored.Page("video").Expanded("newGroup", True))
    End Sub

    <Theory>
    <InlineData("{")>
    <InlineData("null")>
    <InlineData("{""SchemaVersion"":3}")>
    <InlineData("{""Pages"":null}")>
    Public Sub Invalid_or_future_state_resets_only_private_context(json As String)
        Dim invalid As Boolean
        Dim state = SettingsUiContext.Read(json, invalid)
        Assert.True(invalid)
        Assert.Equal("general", state.LastPageId)
        Assert.Empty(state.Pages)
    End Sub

    <Fact>
    Public Sub V1_context_migrates_any_open_group_into_the_share_managers_menu_state()
        Dim invalid As Boolean
        Dim state = SettingsUiContext.Read(
            "{""SchemaVersion"":1,""LastPageId"":""exchange"",""Pages"":{""exchange"":{""Groups"":{""server"":true,""accounts"":false}," &
            """AnchorId"":""exchange/server"",""AnchorOffsetLogical"":12},""startup"":{""Groups"":{""startup"":false}}}}", invalid)
        Assert.False(invalid)
        Assert.Equal(2, state.SchemaVersion)
        ' 210 section 7.2: a page the user worked on with any group open opens its item list
        ' in the new menu; a page with only collapsed groups stays folded.
        Assert.True(state.Page("exchange").NavExpanded)
        Assert.False(state.Page("startup").NavExpanded)
        Assert.True(state.Page("exchange").Expanded("server", False))
        Assert.False(state.Page("exchange").Expanded("accounts", True))
        Assert.Equal("exchange/server", state.Page("exchange").AnchorId)
        Assert.Equal(12, state.Page("exchange").AnchorOffsetLogical)
    End Sub

    <Fact>
    Public Sub V2_context_round_trips_the_menu_expansion_without_touching_group_state()
        Dim state As New SettingsUiContext With {.LastPageId = "exchange"}
        state.Page("exchange").NavExpanded = True
        state.Page("exchange").Groups("server") = False
        state.Page("startup").NavExpanded = False
        Dim invalid As Boolean
        Dim restored = SettingsUiContext.Read(state.ToJson(), invalid)
        Assert.False(invalid)
        Assert.Equal(2, restored.SchemaVersion)
        Assert.True(restored.Page("exchange").NavExpanded)
        Assert.False(restored.Page("startup").NavExpanded)
        ' The viewer's fold map is untouched by the Share Manager's menu flag.
        Assert.False(restored.Page("exchange").Expanded("server", True))
        Assert.Equal("exchange", restored.LastPageId)
    End Sub

    <Fact>
    Public Sub V2_context_round_trips_nav_sections_and_tolerates_absent_field()
        Dim state As New SettingsUiContext With {.LastPageId = "overview"}
        state.NavSections("sec-sharing") = False
        state.NavSections("sec-account") = True
        Dim invalid As Boolean
        Dim restored = SettingsUiContext.Read(state.ToJson(), invalid)
        Assert.False(invalid)
        Assert.Equal(2, restored.SchemaVersion)
        Assert.False(restored.NavSections("sec-sharing"))
        Assert.True(restored.NavSections("sec-account"))

        Dim legacyV2 = SettingsUiContext.Read("{""SchemaVersion"":2,""LastPageId"":""general"",""Pages"":{}}", invalid)
        Assert.False(invalid)
        Assert.NotNull(legacyV2.NavSections)
        Assert.Empty(legacyV2.NavSections)
    End Sub

    <Fact>
    Public Sub Removed_page_and_collapsed_row_fall_back_to_visible_targets()
        Dim state As New SettingsUiContext With {.LastPageId = "removed"}
        Assert.Equal("general", state.ResolvePage({"video", "general"}))
        Dim page As New SettingsPageContext With {.AnchorId = "subtitle"}
        Dim owners As New Dictionary(Of String, String) From {{"subtitle", "video/tracks"}}
        Assert.Equal("video/tracks", page.ResolveAnchor({"video/basic", "video/tracks"}, owners))
        page.AnchorId = "deletedRow"
        Assert.Equal("video/basic", page.ResolveAnchor({"video/basic", "video/tracks"}, owners))
    End Sub

    <Fact>
    Public Sub Null_page_entries_and_unbounded_offsets_are_tolerated()
        Dim invalid As Boolean
        Dim state = SettingsUiContext.Read("{""Pages"":{""deleted"":null,""video"":{""AnchorOffsetLogical"":2147483647}}}", invalid)
        Assert.False(invalid)
        Assert.False(state.Pages.ContainsKey("deleted"))
        Assert.Equal(4096, state.Page("video").AnchorOffsetLogical)
    End Sub

    <Fact>
    Public Sub V2_context_round_trips_rail_width_units_and_clamps_out_of_range_values()
        Dim state As New SettingsUiContext With {.LastPageId = "general", .RailWidthUnits = 380}
        Dim invalid As Boolean
        Dim restored = SettingsUiContext.Read(state.ToJson(), invalid)
        Assert.False(invalid)
        Assert.Equal(2, restored.SchemaVersion)
        Assert.Equal(380, restored.RailWidthUnits)

        Dim absent = SettingsUiContext.Read("{""SchemaVersion"":2,""LastPageId"":""general"",""Pages"":{}}", invalid)
        Assert.False(invalid)
        Assert.Equal(0, absent.RailWidthUnits)

        Dim negative = SettingsUiContext.Read("{""SchemaVersion"":2,""RailWidthUnits"":-50,""Pages"":{}}", invalid)
        Assert.False(invalid)
        Assert.Equal(0, negative.RailWidthUnits)

        Dim huge = SettingsUiContext.Read("{""SchemaVersion"":2,""RailWidthUnits"":999999,""Pages"":{}}", invalid)
        Assert.False(invalid)
        Assert.Equal(8192, huge.RailWidthUnits)
    End Sub
End Class
#End If
