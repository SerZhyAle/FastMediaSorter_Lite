Option Strict On

Imports System.Threading
Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class WindowPlacerFacts

    Private Shared Sub PumpFor(ms As Integer)
        Dim stopAt As Long = Environment.TickCount64 + ms
        While Environment.TickCount64 < stopAt
            Sta.PumpDispatcher()
            Thread.Sleep(10)
        End While
    End Sub

    <Fact>
    Public Sub DefaultRect_CentredOnOwner()
        Dim spec As New WindowSpec("p", Function() "P", Nothing) With {.DefaultWidth = 980, .DefaultHeight = 640, .MinWidth = 720, .MinHeight = 480}
        Dim r As Int32Rect = WindowPlacer.DefaultRect(spec, 1.0, 1.0, New Int32Rect(0, 0, 1920, 1080), New Int32Rect(0, 0, 1920, 1040))
        Assert.Equal(New Int32Rect(470, 220, 980, 640), r)
    End Sub

    <Fact>
    Public Sub DefaultRect_At175()
        Dim spec As New WindowSpec("p", Function() "P", Nothing) With {.DefaultWidth = 980, .DefaultHeight = 640, .MinWidth = 720, .MinHeight = 480}
        Dim r As Int32Rect = WindowPlacer.DefaultRect(spec, 1.0, 1.75, New Int32Rect(0, 0, 2560, 1400), New Int32Rect(0, 0, 2560, 1400))
        Assert.Equal(1715, r.Width)
        Assert.Equal(1120, r.Height)
        Assert.True(r.X >= 0 AndAlso r.Y >= 0 AndAlso r.X + r.Width <= 2560 AndAlso r.Y + r.Height <= 1400)
    End Sub

    <Fact>
    Public Sub DefaultRect_OwnerAtTheEdge_IsMovedInside()
        Dim spec As New WindowSpec("p", Function() "P", Nothing) With {.DefaultWidth = 980, .DefaultHeight = 640, .MinWidth = 720, .MinHeight = 480}
        Dim r As Int32Rect = WindowPlacer.DefaultRect(spec, 1.0, 1.0, New Int32Rect(1800, 900, 400, 300), New Int32Rect(0, 0, 1920, 1040))
        Assert.Equal(980, r.Width)
        Assert.Equal(640, r.Height)
        Assert.True(r.X >= 0 AndAlso r.Y >= 0 AndAlso r.X + r.Width <= 1920 AndAlso r.Y + r.Height <= 1040)
    End Sub

    <Fact>
    Public Sub StoredAtLowerScale_IsBelowMinimum()
        Dim spec As New WindowSpec("p", Function() "P", Nothing) With {.MinWidth = 780, .MinHeight = 400}
        Dim work As New Int32Rect(0, 0, 3840, 2088)
        Assert.True(WindowPlacer.IsBelowMinimum(spec, 1.0, 1.75, New Int32Rect(0, 0, 980, 640), work))
        Assert.False(WindowPlacer.IsBelowMinimum(spec, 1.0, 1.75, New Int32Rect(0, 0, 1365, 700), work))
        Assert.False(WindowPlacer.IsBelowMinimum(spec, 1.0, 1.0, New Int32Rect(0, 0, 980, 640), work))
        Assert.False(WindowPlacer.IsBelowMinimum(spec, 1.0, 3.0, New Int32Rect(0, 0, 1280, 720), New Int32Rect(0, 0, 1280, 720)))

        Dim edSpec As New WindowSpec("ed", Function() "E", Nothing) With {.DefaultWidth = 1100, .DefaultHeight = 800, .MinWidth = 900, .MinHeight = 700}
        Dim edWork As New Int32Rect(0, 0, 1920, 996)
        Dim edDef As Int32Rect = WindowPlacer.DefaultRect(edSpec, 1.0, 1.75, New Int32Rect(0, 0, 1920, 1080), edWork)
        Assert.Equal(896, edDef.Height)
        Assert.False(WindowPlacer.IsBelowMinimum(edSpec, 1.0, 1.75, edDef, edWork))
    End Sub

    <Fact>
    Public Sub KitWindow_ClampsMinSize_OnSourceInitialized_ApplyScale_And_DpiChanged()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim spec As New WindowSpec("clamp-min", Function() "Clamp", Function() NavTree.Single(New PageNode("a", "A", "app.info") With {.Content = Function() New SettingsPage()})) With {
                    .DefaultWidth = 1100,
                    .DefaultHeight = 800,
                    .MinWidth = 900,
                    .MinHeight = 700
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host) With {
                    .Left = -32000,
                    .WorkAreaReader = Function(hwnd) New Int32Rect(0, 0, 1920, 996),
                    .DpiScaleReader = Function(hwnd) 1.75
                }
                Dim moveSnapshots As New List(Of Tuple(Of Int32Rect, Double, Double))()
                w.Placer.Mover = Sub(hwnd, rect) moveSnapshots.Add(Tuple.Create(rect, w.MinWidth, w.MinHeight))
                w.Show()
                Try
                    Assert.NotEmpty(moveSnapshots)
                    Assert.Equal(900.0, moveSnapshots(0).Item2)
                    Assert.Equal(512.0, moveSnapshots(0).Item3)
                    Assert.Equal(900.0, w.MinWidth)
                    Assert.Equal(512.0, w.MinHeight)

                    host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.75))
                    host.RaiseScaleChanged()
                    Sta.PumpDispatcher()
                    Assert.Equal(987.0, w.MinWidth)
                    Assert.Equal(512.0, w.MinHeight)

                    host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
                    w.WorkAreaReader = Function(hwnd) New Int32Rect(0, 0, 1920, 1040)
                    w.NotifyDpiChangedForTest(New DpiScale(1.75, 1.75), New DpiScale(1.0, 1.0))
                    Assert.Equal(900.0, w.MinWidth)
                    Assert.Equal(700.0, w.MinHeight)

                    w.WorkAreaReader = Function(hwnd) New Int32Rect(0, 0, 1920, 984)
                    w.NotifyDpiChangedForTest(New DpiScale(1.0, 1.0), New DpiScale(2.0, 2.0))
                    Assert.Equal(900.0, w.MinWidth)
                    Assert.Equal(442.0, w.MinHeight)
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Stored_IsApplied_And_Maximized()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                host.Placements("k1") = New KitPlacement With {.IsEmpty = False, .Left = 100, .Top = 100, .Width = 2400, .Height = 1600, .Maximized = True}
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim spec As New WindowSpec("pl-1", Function() "P", Function() NavTree.Single(New PageNode("a", "A", "app.info") With {.Content = Function() New SettingsPage()})) With {.PlacementKey = "k1"}
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host) With {.Left = -32000}
                Dim moved As New List(Of Int32Rect)()
                w.Placer.Mover = Sub(hwnd, rect) moved.Add(rect)
                w.Show()
                Try
                    Assert.Single(moved)
                    Assert.Equal(New Int32Rect(100, 100, 2400, 1600), moved(0))
                    Assert.Equal(WindowState.Maximized, w.WindowState)
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub NoKey_NeverSaves_And_MoveBurst_OneSave_And_MaximizedSavesNormal()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim pageFn = Function() NavTree.Single(New PageNode("a", "A", "app.info") With {.Content = Function() New SettingsPage()})

                Dim noKeySpec As New WindowSpec("pl-nokey", Function() "NK", pageFn) With {.PlacementKey = Nothing}
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {noKeySpec}, Array.Empty(Of DialogScene)()))
                Dim w0 As New KitWindow(noKeySpec, host) With {.Left = -32000}
                w0.Show()
                w0.Left = -31900
                w0.Close()
                Assert.Equal(0, host.SavePlacementCalls)

                Dim keySpec As New WindowSpec("pl-burst", Function() "B", pageFn) With {.PlacementKey = "kburst"}
                Dim w1 As New KitWindow(keySpec, host) With {.Left = -32000}
                w1.Placer.SaveDelay = TimeSpan.FromMilliseconds(50)
                w1.Placer.Reader = Function(hwnd) New Int32Rect(100, 100, 800, 600)
                w1.Show()
                Try
                    For i As Integer = 1 To 5
                        w1.Left = -32000 + i * 5
                    Next
                    PumpFor(200)
                    Assert.Equal(1, host.SavePlacementCalls)

                    ' A maximize reports its move while WindowState still reads Normal: the window handle decides.
                    w1.Placer.IsHeldByWindows = Function(hwnd) True
                    w1.Placer.Reader = Function(hwnd) New Int32Rect(-8, -8, 1936, 1216)
                    w1.Left = -31800
                    PumpFor(200)
                    Assert.Equal(800, host.Placements("kburst").Width)
                    w1.Placer.IsHeldByWindows = Function(hwnd) False

                    w1.WindowState = WindowState.Maximized
                    w1.Placer.Reader = Function(hwnd) New Int32Rect(0, 0, 1920, 1080)
                Finally
                    w1.Close()
                End Try

                Dim saved = host.Placements("kburst")
                Assert.Equal(100, saved.Left)
                Assert.Equal(100, saved.Top)
                Assert.Equal(800, saved.Width)
                Assert.Equal(600, saved.Height)
                Assert.True(saved.Maximized)
            End Sub)
    End Sub

End Class
