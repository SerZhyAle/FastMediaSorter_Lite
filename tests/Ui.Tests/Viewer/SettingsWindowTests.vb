Option Strict On

Imports System.Linq
Imports fmsl
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

' FMSWIN-0393 20-B1: the window `settings` (structure/v-settings-a.md 1.1, 1.2, 1.6). Trait Kind=UiModel: these facts
' walk the declaration; none opens a window.
<Trait("Kind", "UiModel")>
Public NotInheritable Class SettingsWindowTests

    ' The 25 node ids of SettingsWindow (external-control is a standalone window since FMSWIN-0778).
    Private Shared ReadOnly PageIds As String() = {
        "general", "recipients", "images", "video", "audio", "documents", "documents-pdf", "documents-epub",
        "documents-text", "documents-html", "documents-converter", "files", "file-types", "explorer-menu", "history", "file-manager",
        "resources", "devices", "ocr", "translation", "hotkeys", "gestures", "storage", "companion-programs", "about"}

    Private Shared Function NewSpec() As WindowSpec
        Return SettingsWindow.Spec(New ViewerFixture().Context())
    End Function

    <Fact>
    Public Sub Spec_Equals_Structure_1_1()
        Dim spec As WindowSpec = NewSpec()
        Assert.Equal("settings", spec.Id)
        Assert.Equal(WindowKind.Shell, spec.Kind)
        Assert.False(spec.Modal)
        Assert.Equal(980, spec.DefaultWidth)
        Assert.Equal(640, spec.DefaultHeight)
        Assert.Equal(780, spec.MinWidth)
        Assert.Equal(400, spec.MinHeight)
        Assert.Equal("SettingsWindow", spec.PlacementKey)
        Assert.Equal("ModernSettingsContext", spec.ContextKey)
        Assert.Equal("settings", spec.HelpSurface)
        Assert.True(spec.Searchable)
        Assert.Equal("general", spec.FirstPage)
        Assert.NotNull(spec.StatusLine)
        Assert.NotNull(spec.StatusLine())
        Assert.Same(SettingsWindow.Aliases, spec.Aliases)
    End Sub

    <Fact>
    Public Sub Aliases_EveryValue_NamesAPageOfTheTree()
        Assert.Equal(26, SettingsWindow.Aliases.Count)
        For Each pair In SettingsWindow.Aliases
            Dim page As String = pair.Value.Split("/"c)(0)
            Assert.True(PageIds.Contains(page, StringComparer.Ordinal), pair.Key & " -> " & pair.Value)
        Next
    End Sub

    <Fact>
    Public Sub Aliases_NoKey_IsACurrentPageId()
        For Each key In SettingsWindow.Aliases.Keys
            Assert.False(PageIds.Contains(key, StringComparer.Ordinal), key)
        Next
    End Sub

    <Fact>
    Public Sub Aliases_Resolve_ThroughTheShellRule()
        Assert.Equal("devices", ShellRules.[Alias]("resources/devices", SettingsWindow.Aliases))
        Assert.Equal("documents-text/text.basic", ShellRules.[Alias]("documents/text.basic", SettingsWindow.Aliases))
    End Sub

    <Fact>
    Public Sub Tree_SevenSections_InTheOrderOfStructure_1_2()
        Dim tree As NavTree = NewSpec().Tree.Invoke()
        Assert.Equal({"main", "viewing", "sec-documents", "files-folders", "network-devices", "image-text", "program"},
                     tree.Sections.Select(Function(s) s.Id).ToArray())
        Assert.Equal(New String() {"", Localization.T("Просмотр"), Localization.T("Документы"), Localization.T("Файлы и папки"),
                                   Localization.T("Сеть и устройства"), Localization.T("Текст на изображениях"), Localization.TC("settings.nav", "Программа")},
                     tree.Sections.Select(Function(s) s.Caption).ToArray())
    End Sub

    <Fact>
    Public Sub Tree_SectionWithNoEntry_IsNotDrawn()
        Dim tree As NavTree = NewSpec().Tree.Invoke()
        Dim rows = NavRailBuilder.Build(tree, New ShellFixtureParts("all", {"exchange-account"}), New ShellFixtureStrings(), ViewerUiCatalog.Catalog(New ViewerFixture().Context()))
        ' no page slice has landed: whatever is drawn, a heading is never the last row and never stands alone.
        For i As Integer = 0 To rows.Count - 1
            If rows(i).Kind = RailRowKind.Heading Then
                Assert.True(i + 1 < rows.Count, "heading with no page: " & rows(i).Id)
                Assert.NotEqual(RailRowKind.Heading, rows(i + 1).Kind)
            End If
        Next
        Assert.DoesNotContain(rows, Function(r) r.Kind = RailRowKind.Heading AndAlso r.Id = "main")
    End Sub

    <Fact>
    Public Sub Catalog_ListsSettings_AfterHotkeys()
        Dim ids = ViewerUiCatalog.Catalog(New ViewerFixture().Context()).Windows.Select(Function(w) w.Id).ToList()
        Assert.True(ids.IndexOf("settings") = ids.IndexOf("hotkeys") + 1)
        Assert.Equal("settings", ViewerUiCatalog.Catalog(New ViewerFixture().Context()).Find("settings").Id)
        Dim ecSpec As WindowSpec = ViewerUiCatalog.Catalog(New ViewerFixture().Context()).Find("external-control")
        Assert.NotNull(ecSpec)
        Assert.Equal(WindowKind.SinglePage, ecSpec.Kind)
        Assert.Equal(720, ecSpec.DefaultWidth)
        Assert.Equal(600, ecSpec.DefaultHeight)
        Assert.Equal(560, ecSpec.MinWidth)
        Assert.Equal(480, ecSpec.MinHeight)
        Assert.True(ecSpec.CloseOnEscape)
    End Sub

    <Fact>
    Public Sub Context_CarriesTheFakeHost()
        Dim fixture As New ViewerFixture()
        Dim ctx As ViewerPageContext = fixture.Context()
        Assert.Same(fixture.SettingsHost, ctx.Host)
        ctx.Host.SetUiLanguage("de")
        ctx.Host.ShowWelcome()
        Assert.Equal({"SetUiLanguage:de", "ShowWelcome"}, fixture.SettingsHost.Calls.ToArray())
    End Sub

End Class
