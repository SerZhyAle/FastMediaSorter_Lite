Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports Fms.UiKit.Probe
Imports Xunit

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
        For Each role In Global.Fms.UiKit.Host.KitPalette.BaseRoles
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
End Class
