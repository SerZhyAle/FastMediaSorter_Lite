#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

''' <summary>The state of the window `settings` (structure 1.4, KIT 8.2). OpenSettings itself, which reaches the viewer
''' window, lives beside Main_Form in src/Main_Form.SettingsHost.vb, so this declaration file names no form type
''' (FMSWIN-0441, source scan S3).</summary>
Friend Module SettingsWindowOpener

    ''' <summary>The Settings window's own context: the same preferences and host as ViewerPageContext.Current, but
    ''' its own Applied. The shared Current.Applied is set and reset by the modal hotkeys opener, so a hotkeys window
    ''' opened while Settings is open would otherwise leave Settings' later changes unapplied (section 6 R-23).</summary>
    Private _settingsContext As ViewerPageContext                          ' a Module: no "Shared" (BC30433)
    Friend Function SettingsContext() As ViewerPageContext                 ' Friend: the opener fact reads it
        If _settingsContext Is Nothing Then
            Dim common As ViewerPageContext = ViewerPageContext.Current   ' not "shared": a VB keyword in any case
            Dim ctx As New ViewerPageContext() With {.Preferences = common.Preferences, .Host = common.Host}
            ctx.Applied = Sub() ctx.Host.ApplyPreferences()
            _settingsContext = ctx
        End If
        Return _settingsContext
    End Function

    ''' <summary>True while the kit window is open; read by SaveSettingsNow for the stored TableOpened.</summary>
    Friend ReadOnly Property IsOpen As Boolean
        Get
            Return KitWindows.Find(SettingsWindow.Id) IsNot Nothing
        End Get
    End Property
End Module

''' <summary>A place of the kit Settings window, after alias and moved-row resolution.</summary>
Friend NotInheritable Class KitSettingsTarget

    Friend Sub New(pageId As String, rowId As String)
        Me.PageId = pageId
        Me.RowId = rowId
    End Sub

    Friend ReadOnly Property PageId As String
    Friend ReadOnly Property RowId As String

End Class

''' <summary>A place of the old Settings window.</summary>
Friend NotInheritable Class OldSettingsPlace

    Friend Sub New(nodeId As String, pageId As String, anchorId As String)
        Me.NodeId = nodeId
        Me.PageId = pageId
        Me.AnchorId = anchorId
    End Sub

    ''' <summary>The node the command line's reply names: the page asked for, a retired id already mapped.</summary>
    Friend ReadOnly Property NodeId As String
    ''' <summary>The old window's page id.</summary>
    Friend ReadOnly Property PageId As String
    ''' <summary>A row or a group id of that page; Nothing = the page itself.</summary>
    Friend ReadOnly Property AnchorId As String

End Class

''' <summary>FMSWIN-0466: which Settings window answers a target while the new one does not draw every page and row.
''' Pure: reads the declarations, opens nothing. The new window's declaration always wins, so a slice that adds a
''' page or a row to it needs no edit here; the two tables only say what the old window has.</summary>
Friend NotInheritable Class SettingsRoute

    Private Sub New()
    End Sub

    ' A node id the new window does not know, current or retired -> the old window's "page" or "page/row or group".
    Private Shared ReadOnly OldNodes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"recipients", "recipients"},
        {"resources", "resources"},
        {"devices", "resources/devices"},
        {"external-control", "resources/external_control_switch"},
        {"documents", "documents"},
        {"documents-pdf", "documents/pdf"},
        {"documents-epub", "documents/epub"},
        {"documents-converter", "documents/converter"},
        {"documents-text", "documents/text.basic"},
        {"documents-html", "documents/html.basic"},
        {"file-types", "files/content"},
        {"history", "files/history"},
        {"hotkeys", "files/custom_hotkeys"},
        {"gestures", "images/gestures"},
        {"resources/devices", "resources/devices"},
        {"resources/external-control", "resources/external_control_switch"},
        {"resources/server", "resources/server"},
        {"documents/pdf", "documents/pdf"},
        {"documents/epub", "documents/epub"},
        {"documents/converter", "documents/converter"},
        {"documents/text.basic", "documents/text.basic"},
        {"documents/text.appearance", "documents/text.appearance"},
        {"documents/text.encoding", "documents/text.encoding"},
        {"documents/text.safety", "documents/text.safety"},
        {"documents/html.basic", "documents/html.basic"},
        {"documents/html.appearance", "documents/html.appearance"},
        {"documents/html.navigation", "documents/html.navigation"},
        {"documents/html.storage", "documents/html.storage"},
        {"documents/html.online", "documents/html.online"},
        {"files/content", "files/content"},
        {"files/history", "files/history"},
        {"files/advanced", "files/advanced"},
        {"images/gestures", "images/gestures"}}

    ' Rows and groups of the old window that stand on a page the new window draws, and that its page may not declare.
    Private Shared ReadOnly OldAnchors As New Dictionary(Of String, String())(StringComparer.OrdinalIgnoreCase) From {
        {"general", New String() {"show_info_overlay", "video_hide_cursor"}},
        {"images", New String() {"gestures", "advanced", "gestures_enabled", "gestures_button", "gestures_threshold",
                                 "gestures_show_hud", "gestures_show_trail", "gestures_customize", "thumbnail_size"}},
        {"video", New String() {"tracks", "video_frames_folder", "shared_audio_settings"}},
        {"files", New String() {"content", "history", "archives", "advanced", "include_subfolders", "included_extensions",
                                "include_document_navigation", "document_extensions", "text_preview_max_kb",
                                "sort_other_files", "other_extensions", "recent_files_limit", "recent_folders_limit",
                                "recent_history", "custom_hotkeys", "image_associations", "video_associations",
                                "live_open_with", "live_auto_cast", "app_commands"}},
        {"ocr", New String() {"recognition"}},
        {"translation", New String() {"overlay"}},
        {"storage", New String() {"ocr", "decode_cache_clear", "thumb_cache_clear", "archive_cache_clear",
                                  "remote_cache_clear", "ocr_cache_clear"}}}

    ' Legacy (oldPage/oldRowOrGroup) pairs whose target moved to a different page or group in the kit window.
    Private Shared ReadOnly MovedAnchors As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"general/show_info_overlay", "images/show_info_overlay"},
        {"general/video_hide_cursor", "video/video_hide_cursor"},
        {"images/gestures", "gestures/gestures"},
        {"images/gestures_enabled", "gestures/gestures_enabled"},
        {"images/gestures_button", "gestures/gestures_button"},
        {"images/gestures_threshold", "gestures/gestures_threshold"},
        {"images/gestures_show_hud", "gestures/gestures_show_hud"},
        {"images/gestures_show_trail", "gestures/gestures_show_trail"},
        {"images/gestures_customize", "gestures/gestures"},
        {"images/advanced", "images/basic"},
        {"images/thumbnail_size", "file-manager/thumbnail_size"},
        {"video/tracks", "video/basic"},
        {"video/shared_audio_settings", "audio"},
        {"files/content", "file-types"},
        {"files/include_subfolders", "file-types/include_subfolders"},
        {"files/included_extensions", "file-types"},
        {"files/include_document_navigation", "file-types/include_document_navigation"},
        {"files/document_extensions", "file-types/document_extensions"},
        {"files/text_preview_max_kb", "file-types/text_preview_max_kb"},
        {"files/sort_other_files", "file-types/sort_other_files"},
        {"files/other_extensions", "file-types/other_extensions"},
        {"files/history", "history/history"},
        {"files/recent_files_limit", "history/recent_files_limit"},
        {"files/recent_folders_limit", "history/recent_folders_limit"},
        {"files/recent_history", "history/history"},
        {"files/archives", "files/secure"},
        {"files/advanced", "file-types/associations"},
        {"files/custom_hotkeys", "hotkeys"},
        {"files/image_associations", "file-types/image_associations"},
        {"files/video_associations", "file-types/video_associations"},
        {"files/live_open_with", "file-types/live_open_with"},
        {"files/live_auto_cast", "file-types/live_auto_cast"},
        {"files/app_commands", "general/app_commands"},
        {"ocr/recognition", "ocr/basic"},
        {"translation/overlay", "translation/basic"},
        {"storage/ocr", "storage/basic"},
        {"resources/resources_intro", "resources"},
        {"resources/external_control_switch", "external-control/external_control_switch"},
        {"resources/external_control_open", "external-control"},
        {"resources/android_app", "about/related_android"}}

    ''' <summary>Resolves any valid Settings node (and optional row or legacy moved row) onto its kit page and row;
    ''' Nothing when the node is unknown or belongs to an absent part.</summary>
    Friend Shared Function ResolveKitTarget(spec As WindowSpec, parts As IInstalledParts, nodeId As String,
                                            rowId As String) As KitSettingsTarget
        If String.IsNullOrEmpty(nodeId) Then Return Nothing
        Dim catalog As New KitCatalog("viewer", {spec}, Array.Empty(Of DialogScene)())
        Dim link As DeepLinkTarget = KitDeepLink.Resolve(catalog, nodeId, parts, windowId:=spec.Id)
        If link.Outcome <> DeepLinkOutcome.Found Then Return Nothing
        Dim effectiveRow As String = If(String.IsNullOrEmpty(rowId), link.GroupId, rowId)
        If Not String.IsNullOrEmpty(effectiveRow) Then
            Dim moved As String = Nothing
            If MovedAnchors.TryGetValue(link.PageId & "/" & effectiveRow, moved) Then
                Dim segments As String() = moved.Split("/"c)
                Dim movedPage As String = segments(0)
                Dim movedRow As String = If(segments.Length > 1, segments(1), Nothing)
                Dim movedLink As DeepLinkTarget = KitDeepLink.Resolve(catalog, movedPage, parts, windowId:=spec.Id)
                If movedLink.Outcome = DeepLinkOutcome.Found Then
                    Return New KitSettingsTarget(movedLink.PageId, movedRow)
                End If
                Return Nothing
            End If
        End If
        Return New KitSettingsTarget(link.PageId, effectiveRow)
    End Function

    ''' <summary>Nothing = the new window answers as it always did: no node, a part that is not installed, a declared
    ''' target, a legacy row mapped onto its new kit page, or an id neither window has. Otherwise the old window's place
    ''' for this target.</summary>
    Friend Shared Function OldPlaceFor(spec As WindowSpec, parts As IInstalledParts, nodeId As String,
                                       rowId As String) As OldSettingsPlace
        If String.IsNullOrEmpty(nodeId) Then Return Nothing
        Dim kitTarget As KitSettingsTarget = ResolveKitTarget(spec, parts, nodeId, rowId)
        If kitTarget IsNot Nothing Then
            If String.IsNullOrEmpty(kitTarget.RowId) OrElse Declares(spec, kitTarget.PageId, kitTarget.RowId) Then
                Return Nothing
            End If
            Return OldRowOfNewPage(spec, kitTarget.PageId, kitTarget.RowId)
        End If
        Dim catalog As New KitCatalog("viewer", {spec}, Array.Empty(Of DialogScene)())
        Dim link As DeepLinkTarget = KitDeepLink.Resolve(catalog, nodeId, parts, windowId:=spec.Id)
        If link.Outcome = DeepLinkOutcome.Unknown Then
            Return OldNode(spec, nodeId, rowId)
        End If
        Return Nothing
    End Function

    ''' <summary>Whether the new window's page draws this group, fixed row or command (several button rows of the old
    ''' window are commands here, of a group or of an action row). It builds the page's declarations, so the route asks
    ''' only about the anchors OldAnchors names. A page that is not a settings page counts as drawing it.</summary>
    Friend Shared Function Declares(spec As WindowSpec, pageId As String, anchorId As String) As Boolean
        Dim page As PageNode = spec.Tree.Invoke().Sections.
            SelectMany(Function(section) If(section.Entries, Array.Empty(Of NavEntry)()).OfType(Of PageNode)()).
            SelectMany(Function(node) {node}.Concat(If(node.Children, Array.Empty(Of PageNode)()))).
            FirstOrDefault(Function(node) String.Equals(node.Id, pageId, StringComparison.OrdinalIgnoreCase))
        Dim content As SettingsPage = TryCast(page?.Content?.Invoke(), SettingsPage)
        If content Is Nothing Then Return True
        Return content.Groups.Any(Function(g) g.Id = anchorId OrElse DrawnIds(g).Contains(anchorId))
    End Function

    Private Shared Function DrawnIds(group As SettingGroup) As IEnumerable(Of String)
        Dim rows As SettingBase() = If(group.Rows, Array.Empty(Of SettingBase)())
        Dim commands As IEnumerable(Of KitCommand) = If(group.Commands, Array.Empty(Of KitCommand)()).
            Concat(rows.Where(Function(row) row.Command IsNot Nothing).Select(Function(row) row.Command)).
            Concat(rows.OfType(Of ActionSetting)().SelectMany(Function(row) If(row.Commands, Array.Empty(Of KitCommand)())))
        Return rows.Select(Function(row) row.Id).Concat(commands.Select(Function(command) command.Id))
    End Function

    Private Shared Function OldRowOfNewPage(spec As WindowSpec, pageId As String, anchorId As String) As OldSettingsPlace
        If pageId Is Nothing OrElse String.IsNullOrEmpty(anchorId) Then Return Nothing
        Dim anchors As String() = Nothing
        If Not OldAnchors.TryGetValue(pageId, anchors) OrElse Not anchors.Contains(anchorId) Then Return Nothing
        If Declares(spec, pageId, anchorId) Then Return Nothing
        Return New OldSettingsPlace(pageId, pageId, anchorId)
    End Function

    Private Shared Function OldNode(spec As WindowSpec, nodeId As String, rowId As String) As OldSettingsPlace
        Dim place As String = Nothing
        If Not OldNodes.TryGetValue(nodeId, place) Then Return Nothing
        Dim parts As String() = place.Split("/"c)
        Dim anchor As String = If(parts.Length > 1, parts(1), Nothing)
        Return New OldSettingsPlace(ReplyNode(spec, nodeId), parts(0), If(String.IsNullOrEmpty(rowId), anchor, rowId))
    End Function

    ''' <summary>FMSWIN-0476: resolves any valid settings node id (drawn in the kit or still old-window-only) to the old
    ''' Table_Form page and anchor when the kit switch is off; Nothing for an unknown id or an absent part.</summary>
    Friend Shared Function OldWindowPlaceFor(spec As WindowSpec, parts As IInstalledParts, nodeId As String,
                                             rowId As String) As OldSettingsPlace
        If String.IsNullOrEmpty(nodeId) Then Return Nothing
        Dim catalog As New KitCatalog("viewer", {spec}, Array.Empty(Of DialogScene)())
        Dim link As DeepLinkTarget = KitDeepLink.Resolve(catalog, nodeId, parts, windowId:=spec.Id)
        Select Case link.Outcome
            Case DeepLinkOutcome.Absent
                Return Nothing
            Case DeepLinkOutcome.Found
                Dim effectiveRow As String = If(String.IsNullOrEmpty(rowId), link.GroupId, rowId)
                Dim place As String = Nothing
                If OldNodes.TryGetValue(link.PageId, place) Then
                    Dim segments As String() = place.Split("/"c)
                    Dim defaultAnchor As String = If(segments.Length > 1, segments(1), Nothing)
                    Return New OldSettingsPlace(link.PageId, segments(0), If(String.IsNullOrEmpty(effectiveRow), defaultAnchor, effectiveRow))
                End If
                Return New OldSettingsPlace(link.PageId, link.PageId, effectiveRow)
            Case Else
                Return OldNode(spec, nodeId, rowId)
        End Select
    End Function

    ''' <summary>FMSWIN-0476: every node id accepted by <c>settings open</c> - drawn kit pages plus old-window pages
    ''' that have not moved into the kit tree yet - in stable order with no duplicates.</summary>
    Friend Shared Function AcceptedNodeIds(spec As WindowSpec, parts As IInstalledParts) As IReadOnlyList(Of String)
        Dim catalog As New KitCatalog("viewer", {spec}, Array.Empty(Of DialogScene)())
        Dim ids As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each id As String In KitDeepLink.DrawnPageIds(catalog, parts, spec.Id)
            If seen.Add(id) Then ids.Add(id)
        Next
        For Each key As String In OldNodes.Keys
            If key.IndexOf("/"c) >= 0 Then Continue For
            If seen.Add(key) Then ids.Add(key)
        Next
        Return ids
    End Function

    Private Shared Function ReplyNode(spec As WindowSpec, nodeId As String) As String
        If spec.Aliases IsNot Nothing Then
            For Each pair As KeyValuePair(Of String, String) In spec.Aliases
                If String.Equals(pair.Key, nodeId, StringComparison.OrdinalIgnoreCase) Then Return pair.Value.Split("/"c)(0)
            Next
        End If
        Return nodeId.ToLowerInvariant()
    End Function

End Class
#End If
