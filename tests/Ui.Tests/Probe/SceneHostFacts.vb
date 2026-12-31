Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Host
Imports Sza.UiKit.Probe
Imports Xunit

<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class SceneHostFacts

    <Fact>
    Public Sub SetIdsAreTheSevenOfTheApi()
        Dim expected = {"viewer-only", "sharing", "scheduling-only", "sharing-exchange", "store", "server", "server-exchange"}
        Assert.Equal(Of String)(expected, SceneSets.Ids)
    End Sub

    <Theory>
    <InlineData("viewer-only", "viewer")>
    <InlineData("sharing", "viewer sharing scheduling exchange-account filedo")>
    <InlineData("scheduling-only", "viewer scheduling")>
    <InlineData("sharing-exchange", "viewer sharing scheduling exchange-account filedo exchange-server")>
    <InlineData("store", "viewer sharing scheduling exchange-account")>
    <InlineData("server", "sharing scheduling service filedo exchange-account")>
    <InlineData("server-exchange", "sharing scheduling service filedo exchange-account exchange-server remote-admin")>
    Public Sub SetPartsMatchTheTable(setId As String, expectedParts As String)
        Dim allParts = {"viewer", "sharing", "scheduling", "exchange-account", "filedo", "exchange-server", "service", "remote-admin"}
        Dim parts = SceneSets.Parts(setId)
        Assert.True(SceneSets.IsKnown(setId))
        Assert.Equal(setId, parts.SetId)
        Assert.Equal(Of String)(expectedParts.Split(" "c).OrderBy(Function(partId) partId, StringComparer.Ordinal),
                               allParts.Where(AddressOf parts.Has).OrderBy(Function(partId) partId, StringComparer.Ordinal))
        Assert.False(parts.Has("VIEWER"))
        Assert.False(parts.Has("restricted"))
    End Sub

    <Fact>
    Public Sub LiveAndUnknownSetThrow()
        Assert.False(SceneSets.IsKnown(SceneSets.Live))
        Assert.False(SceneSets.IsKnown("unknown"))
        Assert.Throws(Of ArgumentException)(Function() SceneSets.Parts(SceneSets.Live))
        Assert.Throws(Of ArgumentException)(Function() SceneSets.Parts("unknown"))
    End Sub

    <Theory>
    <InlineData("light")>
    <InlineData("dark")>
    <InlineData("contrast")>
    Public Sub EveryPaletteHasEveryBaseRole(theme As String)
        Dim palette = ScenePalettes.For(theme)
        Assert.Equal(theme = "contrast", palette.IsHighContrast)
        For Each role In KitPalette.BaseRoles
            Assert.Equal(CByte(255), palette.ColorOf(role).A)
        Next
        If theme = "contrast" Then
            Assert.Equal(palette.ColorOf("Accent"), palette.ColorOf("SelectionFill"))
        End If
    End Sub

    <Fact>
    Public Sub FaultLineHasTheApiForm()
        Dim scene As New ProbeScene With {.ScalePercent = 175, .SetId = "sharing"}
        Dim fault As New ProbeFault(FaultCode.F2, "settings", "video", "video_autoplay", "text cut by" & vbCrLf & "14.0", scene)
        Assert.Equal("F2 settings/video ru 175 sharing compact default video_autoplay: text cut by 14.0", fault.ToString())
    End Sub

    <Fact>
    Public Sub HintDefaultsAreNoneAndEmpty()
        Dim allow = DirectCast(ProbeHint.AllowProperty.DefaultMetadata, FrameworkPropertyMetadata)
        Dim sizeToken = DirectCast(ProbeHint.SizeTokenProperty.DefaultMetadata, FrameworkPropertyMetadata)
        Assert.Equal(ProbeAllow.None, DirectCast(allow.DefaultValue, ProbeAllow))
        Assert.Equal(String.Empty, DirectCast(sizeToken.DefaultValue, String))
        Assert.True(allow.Inherits)
        Assert.False(sizeToken.Inherits)
    End Sub

    <Fact>
    Public Sub SceneHostOverridesMetrics()
        Using SceneLanguage.Apply("ru")
            Dim inner = FixtureHost.ForViewer()
            Dim s100 As New ProbeScene With {.Language = "ru", .SetId = "sharing", .InterfacePercent = 100}
            Dim h100 As New SceneHost(inner, s100, SceneSets.Parts("sharing"))
            Assert.Equal(20.0, h100.Metrics().RowHeight)
            Assert.Equal(1.0, h100.Metrics().Border)

            Dim s150 As New ProbeScene With {.Language = "ru", .SetId = "sharing", .InterfacePercent = 150}
            Dim h150 As New SceneHost(inner, s150, SceneSets.Parts("sharing"))
            Assert.Equal(30.0, h150.Metrics().RowHeight)
            Assert.Equal(1.0, h150.Metrics().Border)
        End Using
    End Sub

    <Fact>
    Public Sub SceneHostNeverSaves()
        Using SceneLanguage.Apply("ru")
            Dim inner = FixtureHost.ForViewer()
            Dim scene As New ProbeScene With {.Language = "ru", .SetId = "sharing"}
            Dim host As New SceneHost(inner, scene, SceneSets.Parts("sharing"))
            host.SaveNavState("ctx", New NavState())
            host.SaveListState("ctx", "list", New ListState())
            host.SavePlacement("place", New KitPlacement())
            Assert.Empty(inner.Saved)
        End Using
    End Sub

    <Fact>
    Public Sub LanguageMismatchThrows()
        Using SceneLanguage.Apply("ru")
            Dim inner = FixtureHost.ForViewer()
            Dim scene As New ProbeScene With {.Language = "de", .SetId = "sharing"}
            Assert.Throws(Of ArgumentException)(Function() New SceneHost(inner, scene, SceneSets.Parts("sharing")))
        End Using
    End Sub

    <Fact>
    Public Sub ApplyRestoresBothLanguages()
        Dim prevViewer = Global.fmsl.Localization.CurrentCode
        Dim prevManager = Global.FastMediaSorterCompanion.Localization.CurrentCode
        Using SceneLanguage.Apply("ar")
            Assert.Equal("ar", Global.fmsl.Localization.CurrentCode)
            Assert.Equal("ar", Global.FastMediaSorterCompanion.Localization.CurrentCode)
        End Using
        Assert.Equal(prevViewer, Global.fmsl.Localization.CurrentCode)
        Assert.Equal(prevManager, Global.FastMediaSorterCompanion.Localization.CurrentCode)
        Assert.Throws(Of ArgumentException)(Function() SceneLanguage.Apply("zz"))
    End Sub

    <StaFact>
    Public Sub AllowIsInherited()
        Dim parent As New Border()
        Dim child As New TextBlock()
        parent.Child = child
        ProbeHint.SetAllow(parent, ProbeAllow.Trim)
        Assert.Equal(ProbeAllow.Trim, ProbeHint.GetAllow(child))
    End Sub

    <Fact>
    Public Sub CatalogsKnowEveryWindowId()
        For Each id In {"settings", "files", "editor", "ask", "hotkeys", "photo-compare", "my-devices"}
            Assert.Equal(Catalogs.Viewer, Catalogs.ProgramOf(id))
        Next
        For Each id In {"share-main", "scheduled-manager", "scheduled-history", "exchange-server", "offered-screen"}
            Assert.Equal(Catalogs.Manager, Catalogs.ProgramOf(id))
        Next
        Assert.Equal(Catalogs.Fixture, Catalogs.ProgramOf(FixtureCatalog.WindowId))
        Assert.Throws(Of ArgumentException)(Function() Catalogs.ProgramOf("nope"))
    End Sub

End Class
