Option Strict On

Imports System.Diagnostics
Imports System.Windows
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class WarmUpFacts

    <Fact>
    Public Sub WarmUp1_ShowsNothing_AndRunsOnce()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim beforeCount As Integer = Application.Current.Windows.Count
                KitApp.WarmUp(1)
                KitApp.WarmUp(1)
                Assert.Empty(KitApp.OpenWindows)
                Assert.Equal(beforeCount, Application.Current.Windows.Count)
            End Sub)
    End Sub

    <Fact>
    Public Sub Factories_AreRegistered()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Assert.True(PageHost.HasBody(GetType(CustomPage)))
                Dim asm = GetType(PageHost).Assembly
                If asm.GetType("Fms.UiKit.Rows.SettingsPageBody") IsNot Nothing Then
                    Assert.True(PageHost.HasBody(GetType(SettingsPage)))
                End If
                If asm.GetType("Fms.UiKit.Lists.ListPageBody") IsNot Nothing Then
                    Assert.True(PageHost.HasBody(GetType(ListPage)))
                End If
            End Sub)
    End Sub

    <Fact>
    <Trait("Kind", "UiTiming")>
    Public Sub WarmUp1_Budget()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim sw As Stopwatch = Stopwatch.StartNew()
                KitApp.WarmUp(1)
                sw.Stop()
                Assert.True(sw.Elapsed.TotalMilliseconds <= 50.0, $"WarmUp(1) took {sw.Elapsed.TotalMilliseconds:F1} ms > 50 ms")
            End Sub)
    End Sub

End Class
