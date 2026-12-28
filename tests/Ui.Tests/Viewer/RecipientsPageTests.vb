Option Strict On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports fmsl
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0476 (20-C2): page `recipients` of the window `settings`.
<Trait("Kind", "UiKit")>
<Collection("ViewerProcessState")>
Public NotInheritable Class RecipientsPageTests

    Private Shared Function BuildPage(fixture As ViewerFixture) As SettingsPage
        Return CType(RecipientsPage.Node(fixture.Context()).Content.Invoke(), SettingsPage)
    End Function

    Private Shared Function TableOf(page As SettingsPage) As ListSpec(Of RecipientSlotRow)
        Dim setting As ListSetting = DirectCast(page.Groups(0).Rows(0), ListSetting)
        Return DirectCast(setting.List, ListSpec(Of RecipientSlotRow))
    End Function

    Private Shared Function RowOf(page As SettingsPage, id As String) As SettingBase
        Return page.Groups.SelectMany(Function(g) g.Rows).First(Function(r) r.Id = id)
    End Function

    Private Shared Function SaveSlots() As String()
        Dim copy(10) As String
        For i As Integer = 0 To 10
            copy(i) = Hardkeys_to_move_mediafile(i)
        Next
        Return copy
    End Function

    Private Shared Sub RestoreSlots(saved As String())
        For i As Integer = 0 To 10
            Hardkeys_to_move_mediafile(i) = saved(i)
        Next
    End Sub

    <Fact>
    Public Sub Node_And_Groups_Match_Structure_3()
        Dim fixture As New ViewerFixture()
        Dim node As PageNode = RecipientsPage.Node(fixture.Context())
        Assert.Equal("recipients", node.Id)
        Assert.Equal("action.send-to", node.Glyph)
        Assert.Equal("settings.destinations", node.HelpId)

        Dim page As SettingsPage = BuildPage(fixture)
        Assert.Equal(New String() {"basic", "overlay"}, page.Groups.Select(Function(g) g.Id).ToArray())
        Assert.Equal(New Boolean() {True, True}, page.Groups.Select(Function(g) g.InitiallyOpen).ToArray())
        Dim listRow As ListSetting = DirectCast(page.Groups(0).Rows(0), ListSetting)
        Assert.Equal("recipients_table", listRow.Id)
        Assert.Equal(11, listRow.MaxRows)
        Assert.Equal(New String() {"recipients_overlay", "recipients_position", "recipients_width",
                                   "recipients_font", "recipients_opacity", "recipients_rows",
                                   "recipients_position_reset"},
                     page.Groups(1).Rows.Select(Function(r) r.Id).ToArray())
    End Sub

    <Fact>
    Public Sub Table_Loads_Eleven_Rows_And_Edits_Slot_1_Only()
        Dim saved As String() = SaveSlots()
        Try
            For i As Integer = 1 To 10 : Hardkeys_to_move_mediafile(i) = String.Empty : Next
            Hardkeys_to_move_mediafile(1) = "C:\Photos\Keep"
            Dim fixture As New ViewerFixture()
            fixture.SettingsHost.SlotVerdicts("C:\Photos\Keep") = New SlotVerdict With {.State = SlotState.WillBeCreated}
            Dim page As SettingsPage = BuildPage(fixture)
            Dim list As ListSpec(Of RecipientSlotRow) = TableOf(page)

            Dim rows = list.Load.Invoke(CancellationToken.None).GetAwaiter().GetResult()
            Assert.Equal(11, rows.Count)
            Assert.Equal(0, rows(0).Slot)
            Assert.Equal("DEL", rows(0).KeyLabel)
            Assert.Equal(1, rows(1).Slot)
            Assert.Equal("C:\Photos\Keep", rows(1).Folder)
            Assert.Equal(10, rows(10).Slot)
            Assert.Equal("0", rows(10).KeyLabel)

            Dim folderCol As ListColumn(Of RecipientSlotRow) = list.Columns.First(Function(c) c.Id = "folder")
            Assert.Equal("status.warning", folderCol.Glyph.Invoke(rows(1)))
            Assert.Equal(Tone.Warning, folderCol.Tone.Invoke(rows(1)))
            Dim details = list.Details.Invoke(rows(1))
            Assert.Single(details)
            Assert.Equal("recipients_slot_health", details(0).Rows(0).Id)
            Assert.Empty(list.Details.Invoke(rows(0)))

            Dim editor As TextCellEditor(Of RecipientSlotRow) = DirectCast(folderCol.Editor, TextCellEditor(Of RecipientSlotRow))
            Assert.False(editor.CanEdit.Invoke(rows(0)))
            Assert.True(editor.CanEdit.Invoke(rows(1)))
            Dim refusal As String = editor.Commit.Invoke(rows(2), "D:\Sorted\").GetAwaiter().GetResult()
            Assert.Null(refusal)
            Assert.Equal("D:\Sorted\", Hardkeys_to_move_mediafile(2))
            Assert.Contains("SaveSettingsNow", fixture.SettingsHost.Calls)
            Assert.Contains("RefreshSlotHealth:D:\Sorted\", fixture.SettingsHost.Calls)
            Assert.Equal(Localization.TF("Задано папок: {0} из 10", 2), page.Groups(0).Summary.Invoke())
        Finally
            RestoreSlots(saved)
        End Try
    End Sub

    <Fact>
    Public Sub Row_0_Disables_Folder_Commands_And_Move_Copy_Call_Host()
        Dim saved As String() = SaveSlots()
        Try
            Dim fixture As New ViewerFixture()
            Dim list As ListSpec(Of RecipientSlotRow) = TableOf(BuildPage(fixture))
            Dim rows = list.Load.Invoke(CancellationToken.None).GetAwaiter().GetResult()

            Dim ctx0 As New CommandContext({"0"}, {rows(0)}, Nothing)
            Dim ctx1 As New CommandContext({"1"}, {rows(1)}, Nothing)
            For Each id As String In {"slot_copy", "slot_browse", "slot_resources", "slot_clear"}
                Dim cmd As KitCommand = list.Commands.First(Function(c) c.Id = id)
                Assert.False(cmd.CanRun.Invoke(ctx0), id)
                Assert.Equal(Localization.T("Для удаления файла папка не нужна."), cmd.DisabledReason.Invoke(ctx0))
            Next
            Dim resourcesCmd As KitCommand = list.Commands.First(Function(c) c.Id = "slot_resources")
            Assert.False(resourcesCmd.CanRun.Invoke(ctx1))
            Assert.Equal(Localization.T("Ресурсов нет: добавьте их на странице «Ресурсы»."), resourcesCmd.DisabledReason.Invoke(ctx1))

            list.Commands.First(Function(c) c.Id = "slot_move").Run.Invoke(ctx1).GetAwaiter().GetResult()
            list.Commands.First(Function(c) c.Id = "slot_copy").Run.Invoke(ctx1).GetAwaiter().GetResult()
            Assert.Contains("DoKey:1", fixture.SettingsHost.Calls)
            Assert.Contains("DoKeyAsCopy:1", fixture.SettingsHost.Calls)
        Finally
            RestoreSlots(saved)
        End Try
    End Sub

    <Fact>
    Public Sub Overlay_Toggle_Gates_SubRows_And_Position_Clears_Custom_Place()
        Dim savedOverlay As Boolean = Is_Show_Recipients_Overlay
        Try
            Is_Show_Recipients_Overlay = False
            Dim fixture As New ViewerFixture()
            fixture.Preferences.RecipientsOverlayHasCustomPosition = True
            fixture.Preferences.RecipientsOverlayPlace = "topRight:10,20"
            Dim page As SettingsPage = BuildPage(fixture)

            Dim pos As ChoiceSetting = DirectCast(RowOf(page, "recipients_position"), ChoiceSetting)
            Assert.False(pos.EnabledWhen.Invoke())
            Assert.Equal(Localization.T("Сначала включите показ таблицы поверх изображения."), pos.DisabledReason.Invoke())
            ' Only the first dependent row carries the disabled-state note so it appears once (FMSWIN-1053).
            For Each subId As String In {"recipients_width", "recipients_font", "recipients_opacity", "recipients_rows", "recipients_position_reset"}
                Dim subRow As SettingBase = RowOf(page, subId)
                Assert.False(subRow.EnabledWhen.Invoke(), subId)
                Assert.Null(subRow.DisabledReason)
            Next

            DirectCast(RowOf(page, "recipients_overlay"), BoolSetting).Write.Invoke(True)
            Assert.True(Is_Show_Recipients_Overlay)
            Assert.True(pos.EnabledWhen.Invoke())
            Assert.Contains("ApplyRecipientsOverlay", fixture.SettingsHost.Calls)
            Assert.Contains("SaveSettingsNow", fixture.SettingsHost.Calls)

            pos.Write.Invoke("bottomRight")
            Assert.Equal("bottomRight", fixture.Preferences.RecipientsOverlayPosition)
            Assert.False(fixture.Preferences.RecipientsOverlayHasCustomPosition)
            Assert.Equal(String.Empty, fixture.Preferences.RecipientsOverlayPlace)

            Dim resetRow As ActionSetting = DirectCast(RowOf(page, "recipients_position_reset"), ActionSetting)
            resetRow.Commands(0).Run.Invoke(New CommandContext(Nothing, Nothing, Nothing)).GetAwaiter().GetResult()
            Assert.Contains("ResetRecipientsOverlayPosition", fixture.SettingsHost.Calls)
        Finally
            Is_Show_Recipients_Overlay = savedOverlay
        End Try
    End Sub

End Class
