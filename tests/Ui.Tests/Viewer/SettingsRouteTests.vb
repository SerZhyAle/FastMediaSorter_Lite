Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports fmsl
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0466: which Settings window answers a target while the new one does not draw every page and row
' (SettingsRoute, src/Ui/Viewer/SettingsWindowOpener.vb). These facts walk declarations; none opens a window.
<Trait("Kind", "UiModel")>
Public NotInheritable Class SettingsRouteTests

    Private Shared ReadOnly AllParts As New ShellFixtureParts("all", {"exchange-account", "share", "scheduled", "exchange"})

    Private Shared Function Spec() As WindowSpec
        Return ViewerUiCatalog.Settings(New ViewerFixture().Context())
    End Function

    Private Shared Function Route(nodeId As String, rowId As String) As OldSettingsPlace
        Return SettingsRoute.OldPlaceFor(Spec(), AllParts, nodeId, rowId)
    End Function

    <Theory>
    <InlineData("files", "include_subfolders", "file-types", "include_subfolders")>
    <InlineData("general", "show_info_overlay", "images", "show_info_overlay")>
    <InlineData("general", "video_hide_cursor", "video", "video_hide_cursor")>
    <InlineData("files", "custom_hotkeys", "hotkeys", Nothing)>
    <InlineData("files", "recent_files_limit", "history", "recent_files_limit")>
    <InlineData("images", "gestures_enabled", "gestures", "gestures_enabled")>
    <InlineData("images", "thumbnail_size", "file-manager", "thumbnail_size")>
    <InlineData("resources", "android_app", "about", "related_android")>
    Public Sub A_moved_legacy_row_resolves_to_its_new_kit_page(nodeId As String, rowId As String,
                                                               expectedPage As String, expectedRow As String)
        Dim resolved As KitSettingsTarget = SettingsRoute.ResolveKitTarget(Spec(), AllParts, nodeId, rowId)
        Assert.NotNull(resolved)
        Assert.Equal(expectedPage, resolved.PageId)
        Assert.Equal(expectedRow, resolved.RowId)
        Assert.Null(Route(nodeId, rowId))
    End Sub

    <Theory>
    <InlineData(Nothing, Nothing)>
    <InlineData("general", Nothing)>
    <InlineData("general", "interface_language")>
    <InlineData("recipients", Nothing)>
    <InlineData("recipients", "recipients_table")>
    <InlineData("video", "video_frames_folder")>
    <InlineData("documents", Nothing)>
    <InlineData("documents-pdf", Nothing)>
    <InlineData("documents-epub", Nothing)>
    <InlineData("documents-text", Nothing)>
    <InlineData("documents-html", Nothing)>
    <InlineData("documents-converter", Nothing)>
    <InlineData("documents/text.encoding", Nothing)>
    <InlineData("documents/html.online", Nothing)>
    <InlineData("file-types", Nothing)>
    <InlineData("file-types", "live_auto_cast")>
    <InlineData("explorer-menu", Nothing)>
    <InlineData("explorer-menu", "explorer_menu_enabled")>
    <InlineData("files/advanced", Nothing)>
    <InlineData("history", Nothing)>
    <InlineData("Hotkeys", Nothing)>
    <InlineData("gestures", Nothing)>
    <InlineData("resources", Nothing)>
    <InlineData("companion-programs", Nothing)>
    <InlineData("resources/server", Nothing)>
    <InlineData("devices", Nothing)>
    <InlineData("resources/devices", Nothing)>
    <InlineData("external-control", Nothing)>
    <InlineData("ocr", "ocr_enabled")>
    <InlineData("file-manager", "file_manager_view_mode")>
    <InlineData("files/archives", Nothing)>
    <InlineData("storage/ocr", Nothing)>
    <InlineData("files", "no_such_row")>
    Public Sub A_target_the_new_window_draws_stays_with_it(nodeId As String, rowId As String)
        Assert.Null(Route(nodeId, rowId))
    End Sub

    <Theory>
    <InlineData("ocr", "ocr_enabled", "ocr", "ocr", "ocr_enabled")>
    <InlineData("recipients", Nothing, "recipients", "recipients", Nothing)>
    <InlineData("video", "video_frames_folder", "video", "video", "video_frames_folder")>
    <InlineData("file-types", Nothing, "file-types", "files", "content")>
    <InlineData("file-types", "live_auto_cast", "file-types", "files", "live_auto_cast")>
    <InlineData("history", Nothing, "history", "files", "history")>
    <InlineData("hotkeys", Nothing, "hotkeys", "files", "custom_hotkeys")>
    <InlineData("gestures", Nothing, "gestures", "images", "gestures")>
    <InlineData("documents", Nothing, "documents", "documents", Nothing)>
    <InlineData("resources", Nothing, "resources", "resources", Nothing)>
    Public Sub OldWindowPlaceFor_Resolves_Every_Page_When_Switch_Is_Off(nodeId As String, rowId As String,
                                                                        node As String, page As String, anchor As String)
        Dim target As OldSettingsPlace = SettingsRoute.OldWindowPlaceFor(Spec(), AllParts, nodeId, rowId)
        Assert.NotNull(target)
        Assert.Equal(node, target.NodeId)
        Assert.Equal(page, target.PageId)
        Assert.Equal(anchor, target.AnchorId)
    End Sub

    <Fact>
    Public Sub AcceptedNodeIds_Lists_Every_Settings_Page_Drawn_Or_Old()
        Dim ids = SettingsRoute.AcceptedNodeIds(Spec(), AllParts)
        For Each required As String In {"general", "recipients", "images", "video", "audio", "files", "file-types",
                                        "explorer-menu", "history", "file-manager", "ocr", "translation", "hotkeys", "gestures",
                                        "storage", "companion-programs", "about", "documents", "resources", "devices", "external-control"}
            Assert.Contains(required, ids)
        Next
    End Sub

    <Theory>
    <InlineData("no-such-page")>
    <InlineData("documents/basic")>
    <InlineData("ocr/recognition")>
    Public Sub An_id_neither_window_answers_is_not_rerouted(nodeId As String)
        Assert.Null(Route(nodeId, Nothing))
    End Sub

End Class
