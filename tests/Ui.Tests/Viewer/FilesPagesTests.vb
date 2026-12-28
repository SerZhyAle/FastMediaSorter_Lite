Option Strict On

Imports System.Linq
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-D2: the pages `files` and `file-manager` of the window `settings` (structure/v-settings-a.md sections 7, 8).
' The row no_confirmation writes a Common_Module flag and thumbnail_size reads two module globals, so the class is in the
' collection that serialises the viewer's process state, and each fact that writes a flag restores it.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class FilesPagesTests

    Private Shared Function BuildFiles(fixture As ViewerFixture) As SettingsPage
        Return CType(FilesPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function BuildManager(fixture As ViewerFixture) As SettingsPage
        Return CType(FileManagerPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function GroupOf(page As SettingsPage, id As String) As SettingGroup
        Return page.Groups.First(Function(g) g.Id = id)
    End Function

    Private Shared Function IdsOf(page As SettingsPage, groupId As String) As String()
        Return GroupOf(page, groupId).Rows.Select(Function(r) r.Id).ToArray()
    End Function

    <Fact>
    Public Sub Files_Node_Has_Purpose_Glyph_And_Help()
        Dim node As PageNode = FilesPage.Node(New ViewerFixture().Context())
        Assert.Equal("files", node.Id)
        Assert.Equal("content.folder", node.Glyph)
        Assert.Equal("settings.files", node.HelpId)
        Assert.Equal(Localization.T("Что происходит при копировании, перемещении и удалении файла и как читаются архивы и защищённые файлы."), node.Purpose)
    End Sub

    <Fact>
    Public Sub Files_Has_Three_Groups_With_The_Rows_Of_Structure_7()
        Dim page As SettingsPage = BuildFiles(New ViewerFixture())
        Assert.Equal(New String() {"basic", "confirm", "secure"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New Boolean() {True, True, False}, page.Groups.Select(Function(g) g.InitiallyOpen).ToArray())
        Assert.Equal(New String() {"advance_after_copy", "name_collision", "after_file_operation", "reveal_status_on_file_op",
                                   "create_missing_destination"}, IdsOf(page, "basic"))
        Assert.Equal(New String() {"delete_to_recycle_bin", "confirm_delete", "no_confirmation", "no_jpeg_confirmation"}, IdsOf(page, "confirm"))
        Assert.Equal(New String() {"archive_entry_limit", "archive_entries_limit", "secure_in_navigation", "secure_remember_minutes",
                                   "secure_show_true_name", "secure_open_with"}, IdsOf(page, "secure"))
        Assert.Equal(Localization.T("Копирование и перемещение"), GroupOf(page, "basic").Caption)
        Assert.Equal(Localization.T("Удаление и подтверждения"), GroupOf(page, "confirm").Caption)
        Assert.Equal(Localization.T("Архивы и защищённые файлы"), GroupOf(page, "secure").Caption)
        Assert.All(page.Groups.SelectMany(Function(g) g.Rows), Sub(r) Assert.Equal(ApplyMode.AtOnce, r.Apply))
    End Sub

    <Fact>
    Public Sub NoConfirmation_Is_A_Plain_Row_That_Writes_The_Flag_And_Saves()
        Dim saved As Boolean = Is_no_request_before_file_operation
        Try
            Dim fixture As New ViewerFixture()
            Dim row As BoolSetting = DirectCast(RowOf(BuildFiles(fixture), "no_confirmation"), BoolSetting)
            Assert.Null(row.EnabledWhen)
            Assert.Null(row.VisibleWhen)
            row.Write.Invoke(True)
            Assert.True(Is_no_request_before_file_operation)
            Assert.True(row.Read.Invoke())
            Assert.Equal(New String() {"SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
            Assert.Equal(0, fixture.AppliedCount)
        Finally
            Is_no_request_before_file_operation = saved
        End Try
    End Sub

    ' One switch silences one kind of question: writing either leaves the other alone.
    <Fact>
    Public Sub NoJpegConfirmation_Is_Its_Own_Switch()
        Dim savedPanel As Boolean = Is_no_request_before_file_operation
        Dim savedJpeg As Boolean = Is_no_request_before_jpeg_recompress
        Try
            Is_no_request_before_file_operation = False
            Is_no_request_before_jpeg_recompress = False
            Dim fixture As New ViewerFixture()
            Dim row As BoolSetting = DirectCast(RowOf(BuildFiles(fixture), "no_jpeg_confirmation"), BoolSetting)
            Assert.Equal("NoRequestBeforeJpegRecompress", row.Key)
            Assert.Null(row.EnabledWhen)
            Assert.Null(row.VisibleWhen)
            row.Write.Invoke(True)
            Assert.True(Is_no_request_before_jpeg_recompress)
            Assert.False(Is_no_request_before_file_operation)
            Assert.Equal(New String() {"SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
        Finally
            Is_no_request_before_file_operation = savedPanel
            Is_no_request_before_jpeg_recompress = savedJpeg
        End Try
    End Sub

    <Fact>
    Public Sub Archive_And_Password_Rows_Use_The_Shared_Bounds_And_Units()
        Dim page As SettingsPage = BuildFiles(New ViewerFixture())
        Dim entry As NumberSetting = DirectCast(RowOf(page, "archive_entry_limit"), NumberSetting)
        Assert.Equal(ModernViewerPreferences.ArchiveMaxEntryMbMin, entry.Minimum)
        Assert.Equal(ModernViewerPreferences.ArchiveMaxEntryMbMax, entry.Maximum)
        Assert.Equal(Localization.T("МБ"), entry.Unit)
        Assert.Equal(Localization.T("Лимит одной записи архива"), entry.Caption)
        Dim remember As NumberSetting = DirectCast(RowOf(page, "secure_remember_minutes"), NumberSetting)
        Assert.Equal(0, remember.Minimum)
        Assert.Equal(480, remember.Maximum)
        Assert.Equal(Localization.T("мин"), remember.Unit)
        Assert.Equal(Localization.T("Помнить пароль"), remember.Caption)
    End Sub

    <Fact>
    Public Sub Secure_Summary_Names_The_Two_Limits()
        Dim fixture As New ViewerFixture()
        Dim summary As String = GroupOf(BuildFiles(fixture), "secure").Summary.Invoke()
        Assert.Contains("512", summary)
        Assert.Contains("20000", summary)
        Assert.StartsWith(Localization.T("Лимит одной записи архива"), summary)
    End Sub

    <Fact>
    Public Async Function OpenWith_Commands_Are_Exclusive_And_Follow_The_Registry() As Task
        Dim fixture As New ViewerFixture()
        Dim page As SettingsPage = BuildFiles(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim action As ActionSetting = DirectCast(RowOf(page, "secure_open_with"), ActionSetting)
        Dim add As KitCommand = action.Commands(0)
        Dim remove As KitCommand = action.Commands(1)
        Assert.Equal(PartState.Ready, add.Availability.Invoke().State)
        Assert.Equal(PartState.Absent, remove.Availability.Invoke().State)

        Dim session As New FixtureSession()
        Await add.Run.Invoke(New CommandContext(Nothing, Nothing, session))
        Assert.True(fixture.SettingsHost.SecureRegistered)
        Assert.Equal(PartState.Absent, add.Availability.Invoke().State)
        Assert.Equal(PartState.Ready, remove.Availability.Invoke().State)
        Assert.Empty(session.Notices)

        Await remove.Run.Invoke(New CommandContext(Nothing, Nothing, session))
        Assert.False(fixture.SettingsHost.SecureRegistered)
        Assert.Equal(PartState.Ready, add.Availability.Invoke().State)
    End Function

    <Fact>
    Public Async Function OpenWith_Failure_Goes_To_The_Status_Line() As Task
        Dim fixture As New ViewerFixture()
        fixture.SettingsHost.SecureWriteResult = False
        Dim page As SettingsPage = BuildFiles(fixture)
        Await page.Refresh.Invoke(Nothing)
        Dim session As New FixtureSession()
        Await DirectCast(RowOf(page, "secure_open_with"), ActionSetting).Commands(0).Run.Invoke(New CommandContext(Nothing, Nothing, session))
        Dim notice = Assert.Single(session.Notices)
        Assert.Equal(Localization.T("Не удалось изменить запись в реестре"), notice.Text)
        Assert.Equal(Tone.Danger, notice.Tone)
        Assert.False(fixture.SettingsHost.SecureRegistered)
    End Function

    <Fact>
    Public Sub FileManager_Node_And_Groups_Follow_Structure_8()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = FileManagerPage.Node(fixture.Context())
        Assert.Equal("file-manager", node.Id)
        Assert.Equal("view.grid", node.Glyph)
        Assert.Equal("settings.filemanager", node.HelpId)
        Dim page As SettingsPage = BuildManager(fixture)
        Assert.Equal(New String() {"display", "places"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.All(page.Groups, Sub(g) Assert.Equal(GroupFlow.Auto, g.Flow))
        Assert.Equal(New String() {"file_manager_view_mode", "file_manager_content_mode", "file_manager_show_hidden_files",
                                   "file_manager_non_media_open_action", "thumbnail_size"}, IdsOf(page, "display"))
        Assert.Equal(New String() {"file_manager_show_local_places", "file_manager_show_resource_places",
                                   "file_manager_show_device_places", "file_manager_remember_sort"}, IdsOf(page, "places"))
        Assert.Equal(Localization.T("Вид и содержимое"), GroupOf(page, "display").Caption)
    End Sub

    <Fact>
    Public Sub ViewMode_Shows_What_The_Left_Pane_Draws_And_A_First_Run_Says_List()
        Dim fixture As New ViewerFixture()
        Dim row As ChoiceSetting = DirectCast(RowOf(BuildManager(fixture), "file_manager_view_mode"), ChoiceSetting)
        Assert.Equal("list", row.Read.Invoke())
        Assert.Equal("list", row.DefaultValue.Invoke())
        fixture.Preferences.FilesPaneModeA = "thumbs"
        Assert.Equal("grid", row.Read.Invoke())
        row.Write.Invoke("list")
        Assert.Equal("details", fixture.Preferences.FilesPaneModeA)
        Assert.Equal("list", fixture.Preferences.FileManagerViewMode)
        Assert.Equal(1, fixture.AppliedCount)
    End Sub

    <Fact>
    Public Sub Thumbnail_Size_Shows_The_Legacy_Tier_And_Stores_A_Tier_Without_Applying()
        Dim width As Integer = Picture_Box_Width_At_Panel
        Dim height As Integer = Picture_Box_Height_At_Panel
        Try
            Picture_Box_Width_At_Panel = 80
            Picture_Box_Height_At_Panel = 80
            Dim fixture As New ViewerFixture()
            Dim row As ChoiceSetting = DirectCast(RowOf(BuildManager(fixture), "thumbnail_size"), ChoiceSetting)
            Assert.Equal(New String() {"96", "128", "192", "256"}, row.Choices.Invoke().Select(Function(c) c.Id).ToArray())
            Assert.Equal(0, fixture.Preferences.PanelThumbnailSize)
            Assert.Equal("96", row.Read.Invoke())
            row.Write.Invoke("192")
            Assert.Equal(192, fixture.Preferences.PanelThumbnailSize)
            Assert.Equal("192", row.Read.Invoke())
            Assert.Equal(New String() {"SaveSettingsNow"}, fixture.SettingsHost.Calls.ToArray())
            Assert.Equal(0, fixture.AppliedCount)
        Finally
            Picture_Box_Width_At_Panel = width
            Picture_Box_Height_At_Panel = height
        End Try
    End Sub

    <Fact>
    Public Sub Tree_Lists_Files_And_FileManager_Under_Files_And_Folders()
        Dim spec As WindowSpec = SettingsWindow.Spec(New ViewerFixture().Context())
        Dim section As NavSection = spec.Tree.Invoke().Sections.First(Function(s) s.Id = "files-folders")
        Assert.Equal(New String() {"files", "file-types", "explorer-menu", "history", "file-manager"}, section.Entries.OfType(Of PageNode)().Select(Function(n) n.Id).ToArray())
    End Sub
End Class
