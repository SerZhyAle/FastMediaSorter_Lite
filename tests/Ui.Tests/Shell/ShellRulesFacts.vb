Option Strict On

Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ShellRulesFacts

    <Fact>
    Public Sub Title_Shell_WithPage()
        Assert.Equal("Обзор - Share Manager", ShellRules.ComposeTitle(WindowKind.Shell, "&Обзор", Nothing, "Share Manager"))
    End Sub

    <Fact>
    Public Sub Title_Shell_NoPage()
        Assert.Equal("T", ShellRules.ComposeTitle(WindowKind.Shell, Nothing, Nothing, "T"))
    End Sub

    <Fact>
    Public Sub Title_SinglePage_IgnoresCaption()
        Assert.Equal("T", ShellRules.ComposeTitle(WindowKind.SinglePage, "P", "D", "T"))
    End Sub

    <Fact>
    Public Sub Title_Canvas_WithDetail()
        Assert.Equal("C:\Photos - T", ShellRules.ComposeTitle(WindowKind.Canvas, "P", "C:\Photos", "T"))
    End Sub

    <Fact>
    Public Sub PlainCaption_DoubledAmpersand()
        Assert.Equal("A & B", ShellRules.PlainCaption("A && B"))
        Assert.Null(ShellRules.PlainCaption(Nothing))
    End Sub

    <Fact>
    Public Sub ResolvePage_RequestedWins()
        Assert.Equal("b", ShellRules.ResolvePage("b", "c", "a", {"a", "b", "c"}, Nothing))
    End Sub

    <Fact>
    Public Sub ResolvePage_RequestedAbsent_FallsToRemembered()
        Assert.Equal("c", ShellRules.ResolvePage("x", "c", "a", {"a", "b", "c"}, Nothing))
    End Sub

    <Fact>
    Public Sub ResolvePage_AliasOfRetiredId()
        Dim aliases As New Dictionary(Of String, String) From {{"old", "b"}}
        Assert.Equal("b", ShellRules.ResolvePage("old", Nothing, Nothing, {"a", "b"}, aliases))
    End Sub

    <Fact>
    Public Sub ResolvePage_AliasLoop_Ends()
        Dim aliases As New Dictionary(Of String, String) From {{"p", "q"}, {"q", "p"}}
        Assert.Equal("a", ShellRules.ResolvePage("p", Nothing, Nothing, {"a"}, aliases))
    End Sub

    <Fact>
    Public Sub ResolvePage_FirstPage_ThenFirstDrawn()
        Assert.Equal("b", ShellRules.ResolvePage(Nothing, Nothing, "b", {"a", "b"}, Nothing))
        Assert.Equal("a", ShellRules.ResolvePage(Nothing, Nothing, "b", {"a", "c"}, Nothing))
    End Sub

    <Fact>
    Public Sub ResolvePage_NothingDrawn()
        Assert.Null(ShellRules.ResolvePage("a", "b", "c", Array.Empty(Of String)(), Nothing))
    End Sub

    <Fact>
    Public Sub RailWidth_Clamps()
        Dim m As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        Assert.Equal(216.0, ShellRules.RailWidth(0.0, m))
        Assert.Equal(176.0, ShellRules.RailWidth(100.0, m))
        Assert.Equal(251.0, ShellRules.RailWidth(250.2, m))
        Assert.Equal(320.0, ShellRules.RailWidth(900.0, m))
    End Sub

    <Fact>
    Public Sub EffectiveRailWidth_RespectsFloorHalfWindowPageMinAndDrawer()
        Dim m As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        ' 0 units -> derived width
        Assert.Equal(216.0, ShellRules.EffectiveRailWidth(0, 216.0, 1000.0, m))
        ' User choice may exceed RailMaxWidth (320) up to min(window - 480, window / 2)
        Assert.Equal(420.0, ShellRules.EffectiveRailWidth(420, 216.0, 1000.0, m))
        ' Never over half the window
        Assert.Equal(500.0, ShellRules.EffectiveRailWidth(700, 216.0, 1000.0, m))
        ' Never leaves page narrower than 480 units
        Assert.Equal(320.0, ShellRules.EffectiveRailWidth(420, 216.0, 800.0, m))
        ' Never under RailMinWidth
        Assert.Equal(176.0, ShellRules.EffectiveRailWidth(100, 216.0, 1000.0, m))
        ' Narrow drawer keeps derived width
        Assert.Equal(216.0, ShellRules.EffectiveRailWidth(420, 216.0, 700.0, m))
        ' Unmeasured window (0) keeps choice above RailMinWidth until first layout
        Assert.Equal(420.0, ShellRules.EffectiveRailWidth(420, 216.0, 0.0, m))
        Assert.Equal(176.0, ShellRules.EffectiveRailWidth(100, 216.0, 0.0, m))
    End Sub

    <Fact>
    Public Sub EffectiveRailWidth_ScalesLogicalUnitsAndConvertsBack()
        Dim m150 As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.5)
        ' 300 logical units * 1.5 = 450, fits inside 1400 (max = min(1400 - 720 = 680, 700) = 680)
        Assert.Equal(450.0, ShellRules.EffectiveRailWidth(300, 324.0, 1400.0, m150))
        ' Narrow drawer at 150% (breakpoint 1080) keeps derived width
        Assert.Equal(324.0, ShellRules.EffectiveRailWidth(300, 324.0, 1000.0, m150))
        ' Round-trip back to logical units clamps to limits
        Assert.Equal(300, ShellRules.RailWidthToUnits(450.0, 1400.0, m150))
        Assert.Equal(176, ShellRules.RailWidthToUnits(50.0, 1400.0, m150))
        Assert.Equal(453, ShellRules.RailWidthToUnits(9999.0, 1400.0, m150))
    End Sub

    <Fact>
    Public Sub DefaultSize_ClampsToWorkArea()
        Dim spec As New WindowSpec("test", Function() "Test", Nothing) With {
            .DefaultWidth = 980,
            .DefaultHeight = 640,
            .MinWidth = 720,
            .MinHeight = 480
        }
        Dim sz As Size = ShellRules.DefaultSize(spec, 1.75, New Size(1280.0, 720.0))
        Assert.Equal(1260.0, sz.Width)
        Assert.Equal(648.0, sz.Height)
    End Sub

    <Fact>
    Public Sub ClampMinSize_ClampsToWorkAreaAndMatchesDefaultSize()
        ' Fits unchanged
        Dim fitsSpec As New WindowSpec("fits", Function() "Fits", Nothing) With {.MinWidth = 900, .MinHeight = 480}
        Dim work175 As New Size(1920.0 / 1.75, 996.0 / 1.75)
        Assert.Equal(New Size(900.0, 480.0), ShellRules.ClampMinSize(fitsSpec, 1.0, work175))

        ' FMSWIN-1246 repro: MinHeight 700 on 1080p @ 175% DPI (work height 996 px)
        Dim edSpec As New WindowSpec("ed", Function() "Ed", Nothing) With {.DefaultWidth = 1100, .DefaultHeight = 800, .MinWidth = 900, .MinHeight = 700}
        Dim edMin As Size = ShellRules.ClampMinSize(edSpec, 1.0, work175)
        Dim edDef As Size = ShellRules.DefaultSize(edSpec, 1.0, work175)
        Assert.Equal(New Size(900.0, 512.0), edMin)
        Assert.True(edMin.Height * 1.75 <= 996.0)
        Assert.Equal(edDef.Height, edMin.Height)

        ' Parity with DefaultSize_ClampsToWorkArea
        Dim paritySpec As New WindowSpec("p", Function() "P", Nothing) With {.DefaultWidth = 980, .DefaultHeight = 640, .MinWidth = 720, .MinHeight = 480}
        Assert.Equal(ShellRules.DefaultSize(paritySpec, 1.75, New Size(1280.0, 720.0)),
                     ShellRules.ClampMinSize(paritySpec, 1.75, New Size(1280.0, 720.0)))

        ' Combined DPI + in-app scale exceeding both axes
        Assert.Equal(New Size(987.0, 512.0), ShellRules.ClampMinSize(fitsSpec, 1.75, work175))

        ' Edge cases on ClampMinAxis
        Assert.Equal(700.0, ShellRules.ClampMinAxis(700.0, 0.0))
        Assert.Equal(700.0, ShellRules.ClampMinAxis(700.0, -50.0))
        Assert.Equal(700.0, ShellRules.ClampMinAxis(700.0, Double.NaN))
        Assert.Equal(700.0, ShellRules.ClampMinAxis(700.0, Double.PositiveInfinity))
        Assert.Equal(0.0, ShellRules.ClampMinAxis(-10.0, 800.0))
        Assert.Equal(0.0, ShellRules.ClampMinAxis(Double.NaN, 800.0))
        Assert.Equal(0.0, ShellRules.ClampMinAxis(Double.PositiveInfinity, 800.0))
    End Sub

End Class
