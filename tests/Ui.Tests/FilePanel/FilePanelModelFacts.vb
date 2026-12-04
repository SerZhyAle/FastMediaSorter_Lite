Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace FilePanel

    <Collection("UiSerial")>
    Public Class FilePanelModelFacts

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Window_is_canvas_with_one_custom_page_and_expected_metadata()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim win As WindowSpec = FilePanelWindow.Window(ctx)

                Assert.Equal(FilePanelWindow.WindowId, win.Id)
                Assert.Equal(WindowKind.Canvas, win.Kind)
                Assert.True(win.Modal)
                Assert.False(win.Searchable)
                Assert.Equal("thumbnail-panel", win.HelpSurface)
                Assert.Equal("PicturePanel", win.PlacementKey)
                Assert.Equal("files", win.ContextKey)
                Assert.NotNull(win.StatusLine)

                Dim pages = ModelWalk.Pages(win.Tree.Invoke())
                Assert.Single(pages)
                Assert.Equal(FilePanelWindow.PageId, pages(0).Id)
                Assert.False(String.IsNullOrWhiteSpace(pages(0).Purpose))

                Dim content As PageContent = pages(0).Content.Invoke()
                Dim custom As CustomPage = Assert.IsType(Of CustomPage)(content)
                Assert.NotNull(custom.Create)
                Assert.NotNull(custom.Scenes)
                Assert.True(custom.Scenes.Length >= 9)
                For Each sc As ProbeSceneSpec In custom.Scenes
                    Assert.False(sc.State.StartsWith("view:", StringComparison.OrdinalIgnoreCase))
                Next
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Pane_list_declares_canvas_selection_modes_and_six_columns()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim list As ListSpec(Of PanelFileRow) = FilePanelWindow.PaneList(ctx, ctx.Panel.PaneA)

                Assert.True(list.MultiSelect)
                Assert.True(list.MarkMode)
                Assert.True(list.RubberBand)
                Assert.Equal(ColumnSizing.Computed, list.Sizing)
                Assert.Equal("cmd.open", list.DefaultCommand)
                Assert.Equal(6, list.Columns.Length)

                Dim byId = list.Columns.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
                Assert.True(byId("col.name").Required)
                Assert.True(byId("col.name").DefaultVisible)
                Assert.True(byId("col.kind").DefaultVisible)
                Assert.True(byId("col.size").DefaultVisible)
                Assert.True(byId("col.modified").DefaultVisible)
                Assert.False(byId("col.ext").DefaultVisible)
                Assert.False(byId("col.ext").Sortable)
                Assert.False(byId("col.folder").DefaultVisible)
                Assert.False(byId("col.folder").Sortable)
                Assert.True(byId("col.folder").LtrValue)
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Navigation_commands_explain_why_they_are_disabled_in_triage()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim cmds As KitCommand() = ctx.Panel.WindowCommands()
                Dim byId = cmds.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)
                Dim emptyCtx As New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), Nothing)

                For Each navId As String In {"cmd.back", "cmd.forward", "cmd.up"}
                    Dim cmd As KitCommand = byId(navId)
                    Assert.False(String.IsNullOrWhiteSpace(cmd.Caption))
                    Assert.False(cmd.CanRun.Invoke(emptyCtx))
                    Assert.False(String.IsNullOrWhiteSpace(cmd.DisabledReason.Invoke(emptyCtx)))
                Next

                Assert.True(byId("cmd.refresh").CanRun.Invoke(emptyCtx))
                Assert.False(byId("cmd.open").CanRun.Invoke(emptyCtx))

                Dim oneRowCtx As New CommandContext({"D:\Photos\2026\IMG_0001.jpg"}, Array.Empty(Of Object)(), Nothing)
                Assert.True(byId("cmd.open").CanRun.Invoke(oneRowCtx))
            End Using
        End Sub

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Async Function Triage_open_closes_window_with_triage_path() As Task
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim session As New FixtureSession()
                ctx.Panel.Attach(session)
                Dim rows As IReadOnlyList(Of PanelFileRow) = Await ctx.Panel.PaneA.LoadAsync(CancellationToken.None)
                Assert.Equal(12, rows.Count)

                Dim openCmd As KitCommand = ctx.Panel.Commands(ctx.Panel.PaneA).First(Function(c) c.Id = "cmd.open")
                Dim cmdCtx As New CommandContext({rows(0).Identity}, {rows(0)}, session)
                Await openCmd.Run.Invoke(cmdCtx)

                Dim result As FilePanelResult = Assert.IsType(Of FilePanelResult)(session.CloseResult)
                Assert.Null(result.ManagerChoice)
                Assert.Equal(rows(0).Path, result.TriagePath)
            End Using
        End Function

        <Fact> <Trait("Kind", "UiModel")> <Trait("Window", "files")>
        Public Sub Window_is_registered_in_viewer_catalog()
            Using SceneLanguage.Apply("ru")
                Dim ctx As ViewerPageContext = ViewerFixture.Context("default")
                Dim catalog As KitCatalog = ViewerUiCatalog.Catalog(ctx)
                Assert.NotNull(catalog.Find(FilePanelWindow.WindowId))
                Assert.Contains(catalog.Dialogs, Function(d) String.Equals(d.Id, FilePanelWindow.ExchangeAttachDialogId, StringComparison.Ordinal))
            End Using
        End Sub

    End Class

End Namespace
