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

End Class
