#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    ''' <summary>Slices 23-K and 23-K2: the view menu of window <c>files</c> and what it stores.</summary>
    <Collection("UiSerial")>
    <Trait("Kind", "UiModel")>
    <Trait("Window", "files")>
    Public Class FilePanelViewFacts

        <Fact>
        Public Sub Choosing_a_mode_writes_the_pane_value_and_the_older_one()
            InLivePanel(
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    Dim mode = Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.mode")

                    mode.Write.Invoke("list")
                    Assert.Equal("list", prefs.FilesPaneModeA)
                    Assert.Equal("list", prefs.PanelViewMode)
                    Assert.Equal("list", prefs.FileManagerViewMode)
                    Assert.Equal("list", mode.Read.Invoke())

                    prefs.PanelViewMode = "grid"
                    mode.Write.Invoke("details")
                    Assert.Equal("details", prefs.FilesPaneModeA)
                    Assert.Equal("list", prefs.PanelViewMode)
                    Assert.Equal("details", prefs.FilesPaneModeB)
                End Sub)
        End Sub

        <Fact>
        Public Sub The_settings_view_mode_reaches_both_panes_of_the_next_window()
            Dim ctx = ViewerFixture.Context("default")
            Dim prefs = ctx.Files.Preferences()
            For Each choice As String In {"grid", "list"}
                FileManagerPage.ChooseViewMode(prefs, choice)
                Dim panel As New FilePanelController(ctx, isProbe:=False)
                ctx.Panel = panel
                Try
                    Dim expected As String = If(choice = "grid", FilePanelView.Thumbnails, FilePanelView.Details)
                    Assert.Equal(expected, panel.PaneA.ViewMode)
                    Assert.Equal(expected, panel.PaneB.ViewMode)
                Finally
                    panel.EndSession()
                End Try
            Next
        End Sub

        <Fact>
        Public Sub The_second_pane_and_the_tree_are_stored()
            InLivePanel(
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    Row(Of BoolSetting)(ctx, panel.PaneA, "view.two_panes").Write.Invoke(True)
                    Assert.True(prefs.FilesTwoPanes)
                    Row(Of BoolSetting)(ctx, panel.PaneA, "view.tree").Write.Invoke(False)
                    Assert.False(prefs.FilesShowTree)
                    Assert.False(panel.ShowTree)
                End Sub)
        End Sub

        <Fact>
        Public Sub Hidden_files_and_content_are_written_to_the_older_values()
            InLivePanel(
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    Dim hidden = Row(Of BoolSetting)(ctx, panel.PaneA, "view.hidden")
                    hidden.Write.Invoke(True)
                    Assert.True(prefs.FileManagerShowHiddenFiles)
                    Assert.True(hidden.Read.Invoke())

                    Dim content = Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.content")
                    For Each value As String In {"documents", "all", "media"}
                        content.Write.Invoke(value)
                        Assert.Equal(value, prefs.FileManagerContentMode)
                        Assert.Equal(value, content.Read.Invoke())
                    Next
                    ' A viewing list shows what the viewer holds: neither option applies to it.
                    Assert.False(hidden.EnabledWhen.Invoke())
                    Assert.False(content.EnabledWhen.Invoke())
                End Sub)
        End Sub

        <Fact>
        Public Sub The_new_values_survive_an_export_and_an_import()
            Dim prefs As New ModernViewerPreferences() With {
                .FilesPaneModeA = "list", .FilesPaneModeB = "thumbs", .FilesShowTree = False, .FilesTwoPanes = True}
            Dim reloaded As ModernViewerPreferences = ModernViewerPreferences.FromJson(prefs.ExportJson(includePersonalData:=True))
            Assert.Equal("list", reloaded.FilesPaneModeA)
            Assert.Equal("thumbs", reloaded.FilesPaneModeB)
            Assert.False(reloaded.FilesShowTree)
            Assert.True(reloaded.FilesTwoPanes)
        End Sub

        <Fact>
        Public Sub Every_row_and_menu_entry_says_what_it_does()
            Using SceneLanguage.Apply("ru")
                InLivePanel(
                    Sub(ctx, panel)
                        For Each row As SettingBase In FilePanelView.Rows(ctx, panel.PaneA)
                            Assert.False(String.IsNullOrWhiteSpace(row.Caption), row.Id)
                            Assert.False(String.IsNullOrWhiteSpace(row.Description), row.Id)
                        Next
                        Dim menu = FilePanelView.Menu(ctx, panel.PaneA)
                        Assert.Equal(New String() {"view.mode", "view.cycle", "view.two_panes", "view.tree", "view.columns",
                                                   "view.order", "view.thumb_size", "view.hidden", "view.content"},
                                     menu.Select(Function(item) item.Id).ToArray())
                        Dim columns = menu.Single(Function(item) item.Id = "view.columns").Submenu.Invoke()
                        Dim name = columns.Single(Function(item) item.Id = "view.columns.col.name")
                        Dim context As CommandContext = panel.ActiveContext()
                        Assert.False(name.CanRun.Invoke(context))
                        Assert.False(String.IsNullOrWhiteSpace(name.DisabledReason.Invoke(context)))
                    End Sub)
            End Using
        End Sub

        <Fact>
        Public Sub View_menu_captions_do_not_repeat_and_subtitles_have_no_trailing_sentence_mark()
            Dim trailingMarks As Char() = {"."c, ChrW(&H964), ChrW(&H6D4), ChrW(&H3002)}
            InLivePanel(
                Sub(ctx, panel)
                    For Each code As String In SceneLanguage.Codes
                        Using SceneLanguage.Apply(code)
                            Dim parentCaption As String = Localization.T("Вид")
                            Dim rows = FilePanelView.Rows(ctx, panel.PaneA)
                            Dim menu = FilePanelView.Menu(ctx, panel.PaneA)
                            Dim modeRow = rows.Single(Function(item) item.Id = "view.mode")
                            Dim modeMenu = menu.Single(Function(item) item.Id = "view.mode")
                            Dim cycleMenu = menu.Single(Function(item) item.Id = "view.cycle")

                            Assert.False(String.Equals(modeRow.Caption, parentCaption, StringComparison.OrdinalIgnoreCase),
                                         code & ": view.mode row caption repeats cmd.view")
                            Assert.False(String.Equals(modeMenu.Caption, parentCaption, StringComparison.OrdinalIgnoreCase),
                                         code & ": view.mode menu caption repeats cmd.view")
                            Assert.False(String.Equals(modeMenu.Caption, cycleMenu.Caption, StringComparison.OrdinalIgnoreCase),
                                         code & ": view.mode caption repeats view.cycle")

                            For Each row As SettingBase In rows
                                Assert.False(String.IsNullOrWhiteSpace(row.Description), code & ": " & row.Id)
                                Assert.False(trailingMarks.Contains(row.Description.TrimEnd()(row.Description.TrimEnd().Length - 1)),
                                             code & ": trailing mark in row description for " & row.Id & ": " & row.Description)
                            Next

                            For Each item As KitCommand In menu
                                If Not String.IsNullOrEmpty(item.Description) Then
                                    Dim trimmed As String = item.Description.TrimEnd()
                                    Assert.False(trailingMarks.Contains(trimmed(trimmed.Length - 1)),
                                                 code & ": trailing mark in menu description for " & item.Id & ": " & item.Description)
                                End If
                            Next
                        End Using
                    Next

                    Using SceneLanguage.Apply("ru")
                        Assert.Equal("Режим отображения", Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.mode").Caption)
                        Assert.Equal("Размер карточек в панели предварительного просмотра",
                                     Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.thumb_size").Description)
                    End Using

                    Using SceneLanguage.Apply("en")
                        Assert.Equal("Display mode", Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.mode").Caption)
                        Assert.Equal("Size of cards in the preview panel",
                                     Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.thumb_size").Description)
                    End Using
                End Sub)
        End Sub

        Private Shared Function Row(Of T As SettingBase)(ctx As ViewerPageContext, pane As PaneModel, id As String) As T
            Return DirectCast(FilePanelView.Rows(ctx, pane).Single(Function(item) item.Id = id), T)
        End Function

        Private Shared Sub InLivePanel(body As Action(Of ViewerPageContext, FilePanelController))
            Dim ctx = ViewerFixture.Context("default")
            Dim panel As New FilePanelController(ctx, isProbe:=False)
            ctx.Panel = panel
            Try
                body.Invoke(ctx, panel)
            Finally
                panel.EndSession()
            End Try
        End Sub

    End Class

End Namespace
#End If
