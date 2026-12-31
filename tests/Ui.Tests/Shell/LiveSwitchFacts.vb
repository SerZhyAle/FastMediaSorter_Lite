Option Strict On

Imports System.Diagnostics
Imports System.Globalization
Imports System.Linq
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class LiveSwitchFacts

    Private Shared Function RenderGlyphPixels(flow As FlowDirection, glyphId As String, side As Integer) As Byte()
        Dim container As New Border With {
            .FlowDirection = flow,
            .Width = side,
            .Height = side,
            .Child = New KitGlyph With {
                .GlyphId = glyphId,
                .Side = side,
                .Ink = Brushes.White
            }
        }
        RenderOptions.SetEdgeMode(container, EdgeMode.Aliased)
        container.Measure(New Size(side, side))
        container.Arrange(New Rect(0, 0, side, side))
        container.UpdateLayout()
        Dim bmp As New RenderTargetBitmap(side, side, 96.0, 96.0, PixelFormats.Pbgra32)
        bmp.Render(container)
        Dim pixels(side * side * 4 - 1) As Byte
        bmp.CopyPixels(pixels, side * 4, 0)
        Return pixels
    End Function

    <Fact>
    Public Sub K5_LiveSwitch_KeepsWindowAndState()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0) With {.LanguageCode = "ru", .UiCulture = New CultureInfo("ru")}
                Dim stubs As New List(Of Tuple(Of String, StubPageBody))()
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          Dim st As New StubPageBody(p, c)
                                          st.CapturedState = New PageState With {.Groups = New Dictionary(Of String, Boolean) From {{"g1", False}}}
                                          stubs.Add(Tuple.Create(p.Id, st))
                                          Return st
                                      End Function)

                Dim makeTree As Func(Of NavTree) =
                    Function()
                        Dim caption As String = If(host.LanguageCode = "ar", "المجلدات", "Общие папки")
                        Dim folders As New PageNode("folders", caption, "content.folder") With {
                            .IdentityInk = "sample",
                            .Content = Function() New SettingsPage()
                        }
                        Return New NavTree With {.Sections = New NavSection() {New NavSection("s", "S") With {.Entries = New NavEntry() {folders}}}}
                    End Function

                Dim spec As New WindowSpec("k5-win", Function() If(host.LanguageCode = "ar", "المدير", "Менеджер"), makeTree) With {
                    .MinWidth = 720,
                    .MinHeight = 440
                }
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, "folders")
                w.Left = -32000
                w.WorkAreaReader = Function(hwnd) New Int32Rect(0, 0, 1920, 1040)
                w.DpiScaleReader = Function(hwnd) 1.0
                w.Placer.Mover = Sub(hwnd, rect) Return
                Try
                    Dim hwndBefore As IntPtr = New WindowInteropHelper(w).Handle
                    Assert.NotEqual(IntPtr.Zero, hwndBefore)
                    Dim bodyBefore = w.Pages.CurrentBody
                    Dim restoresBeforeTheme As Integer = DirectCast(bodyBefore, StubPageBody).RestoreStateCalls
                    Dim titleBarCallsBefore As Integer = host.ApplyTitleBarCalls

                    ' 1. Theme switch: dark -> light (no page rebuild)
                    host.SetPalette(New KitPalette(False, False, HostTypeFacts.LightBaseColors()))
                    host.RaiseThemeChanged()
                    Sta.PumpDispatcher()
                    Assert.Same(bodyBefore, w.Pages.CurrentBody)
                    Assert.Equal(restoresBeforeTheme, DirectCast(bodyBefore, StubPageBody).RestoreStateCalls)
                    Assert.Equal(titleBarCallsBefore + 1, host.ApplyTitleBarCalls)

                    ' 2. Scale switch: 1.0 -> 1.75
                    host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.75))
                    host.RaiseScaleChanged()
                    Sta.PumpDispatcher()

                    ' 3. Language switch: ru -> ar (RTL)
                    host.LanguageCode = "ar"
                    host.UiCulture = New CultureInfo("ar")
                    host.IsRightToLeft = True
                    host.RaiseLanguageChanged()
                    Sta.PumpDispatcher()

                    Assert.Single(KitApp.OpenWindows)
                    Assert.Same(w, KitApp.OpenWindows(0))
                    Assert.Equal(hwndBefore, New WindowInteropHelper(w).Handle)
                    Assert.Equal("folders", w.CurrentPageId)
                    Assert.Equal(FlowDirection.RightToLeft, w.FlowDirection)
                    Dim expectedMin As Size = ShellRules.ClampMinSize(spec, 1.75, w.ActiveLogicalWorkArea(hwndBefore))
                    Assert.Equal(expectedMin.Width, w.MinWidth)

                    Dim latestStub As StubPageBody = DirectCast(w.Pages.CurrentBody, StubPageBody)
                    Assert.NotNull(latestStub.LastRestoredState)
                    Assert.False(latestStub.LastRestoredState.Groups("g1"))
                    Assert.Equal("المجلدات", w.Rail.Rows.First(Function(r) r.Id = "folders").Caption)
                    Assert.Equal("المجلدات - المدير", w.Title)

                    Dim surfaceBrush = DirectCast(Application.Current.Resources("Theme.SurfaceWindow"), SolidColorBrush)
                    Assert.Equal(host.Palette().ColorOf("SurfaceWindow"), surfaceBrush.Color)
                    Assert.Equal(35.0, CDbl(Application.Current.Resources("Metric.RowHeight")))
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Language_WithPendingDraft_KeepsBodyUntilDraftEnds_And_HighContrastHeaderInk()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                Dim firstStub As StubPageBody = Nothing
                Dim count As Integer = 0
                PageHost.RegisterBody(GetType(SettingsPage),
                                      Function(p, c, s, h)
                                          count += 1
                                          Dim st As New StubPageBody(p, c)
                                          If count = 1 Then
                                              st.HasPendingDraft = True
                                              firstStub = st
                                          End If
                                          Return st
                                      End Function)

                Dim page As New PageNode("p1", "P1", "content.folder") With {.IdentityInk = "sample", .Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("draft-lang", Function() "Win", Function() NavTree.Single(page))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, "p1")
                w.Left = -32000
                Try
                    host.LanguageCode = "en"
                    host.RaiseLanguageChanged()
                    Sta.PumpDispatcher()
                    Assert.Same(firstStub, w.Pages.CurrentBody)

                    firstStub.HasPendingDraft = False
                    firstStub.RaiseStateChanged()
                    Sta.PumpDispatcher()
                    Assert.NotSame(firstStub, w.Pages.CurrentBody)

                    host.IsHighContrast = True
                    host.SetPalette(New KitPalette(False, True, HostTypeFacts.LightBaseColors()))
                    host.RaiseThemeChanged()
                    Sta.PumpDispatcher()
                    Dim inkBrush = DirectCast(w.HeaderControl.GlyphInk, SolidColorBrush)
                    Assert.Equal(host.Palette().ColorOf("TextPrimary"), inkBrush.Color)
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub PartsChange_RebuildsRailAndPage_LeavesAGonePage_And_KeepsADraft()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                host.FixtureParts.SetParts("viewer")
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))

                Dim home As New PageNode("home", "Home", "content.folder") With {.Content = Function() New SettingsPage()}
                Dim folders As New PageNode("folders", "Folders", "content.folder") With {
                    .Part = "sharing", .Content = Function() New SettingsPage()}
                Dim makeTree As Func(Of NavTree) =
                    Function() New NavTree With {.Sections = New NavSection() {
                        New NavSection("s", "S") With {.Entries = New NavEntry() {home, folders}}}}
                Dim spec As New WindowSpec("parts-win", Function() "Win", makeTree)
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, "home")
                w.Left = -32000
                Try
                    Assert.DoesNotContain(w.Rail.Rows, Function(r) r.Id = "folders")
                    Dim homeBefore = w.Pages.CurrentBody

                    ' 1. A part appears: its page is drawn, the open page stays selected and is built again.
                    host.FixtureParts.AddPart("sharing")
                    host.RaisePartsChanged()
                    Sta.PumpDispatcher()
                    Assert.Contains(w.Rail.Rows, Function(r) r.Id = "folders")
                    Assert.Equal("home", w.CurrentPageId)
                    Assert.NotSame(homeBefore, w.Pages.CurrentBody)

                    ' 2. The open page's part goes away: the window moves to a page that exists.
                    w.Navigate("folders")
                    Sta.PumpDispatcher()
                    Assert.Equal("folders", w.CurrentPageId)
                    host.FixtureParts.RemovePart("sharing")
                    host.RaisePartsChanged()
                    Sta.PumpDispatcher()
                    Assert.DoesNotContain(w.Rail.Rows, Function(r) r.Id = "folders")
                    Assert.Equal("home", w.CurrentPageId)

                    ' 3. A page with a draft keeps its body until the draft ends.
                    Dim drafting As StubPageBody = DirectCast(w.Pages.CurrentBody, StubPageBody)
                    drafting.HasPendingDraft = True
                    host.RaisePartsChanged()
                    Sta.PumpDispatcher()
                    Assert.Same(drafting, w.Pages.CurrentBody)
                    drafting.HasPendingDraft = False
                    drafting.RaiseStateChanged()
                    Sta.PumpDispatcher()
                    Assert.NotSame(drafting, w.Pages.CurrentBody)
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub JumpMark_IsMirroredRightToLeft()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Const side As Integer = 16
                Dim ltr As Byte() = RenderGlyphPixels(FlowDirection.LeftToRight, "nav.open-external", side)
                Dim rtl As Byte() = RenderGlyphPixels(FlowDirection.RightToLeft, "nav.open-external", side)

                Dim anyNonZero As Boolean = ltr.Any(Function(b) b <> 0)
                If Not anyNonZero Then
                    Assert.Fail("JumpMark_IsMirroredRightToLeft: no interactive desktop (RenderTargetBitmap blank)")
                End If

                Dim flipped(ltr.Length - 1) As Byte
                For y As Integer = 0 To side - 1
                    For x As Integer = 0 To side - 1
                        Dim srcIdx As Integer = (y * side + x) * 4
                        Dim dstIdx As Integer = (y * side + (side - 1 - x)) * 4
                        flipped(dstIdx) = ltr(srcIdx)
                        flipped(dstIdx + 1) = ltr(srcIdx + 1)
                        flipped(dstIdx + 2) = ltr(srcIdx + 2)
                        flipped(dstIdx + 3) = ltr(srcIdx + 3)
                    Next
                Next

                Assert.Equal(flipped, rtl)
                Assert.NotEqual(ltr, rtl)
            End Sub)
    End Sub

    <Fact>
    <Trait("Kind", "UiTiming")>
    Public Sub Budgets()
        Sta.Run(
            Sub()
                KitApp.CloseAll()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))
                Dim page As New PageNode("p1", "Page 1", "app.info") With {.Content = Function() New SettingsPage()}
                Dim spec As New WindowSpec("budget-win", Function() "Budget", Function() NavTree.Single(page))
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As KitWindow = KitApp.OpenWindow(spec, IntPtr.Zero, "p1")
                w.Left = -32000
                Try
                    Dim themeTimes As New List(Of Double)()
                    Dim scaleTimes As New List(Of Double)()
                    Dim langTimes As New List(Of Double)()

                    For i As Integer = 0 To 4
                        Dim dark As Boolean = (i Mod 2 = 0)
                        host.SetPalette(New KitPalette(dark, False, If(dark, HostTypeFacts.DarkBaseColors(), HostTypeFacts.LightBaseColors())))
                        Dim sw = Stopwatch.StartNew()
                        host.RaiseThemeChanged()
                        Sta.PumpDispatcher()
                        sw.Stop()
                        themeTimes.Add(sw.Elapsed.TotalMilliseconds)

                        host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, If(dark, 1.0, 1.25)))
                        sw.Restart()
                        host.RaiseScaleChanged()
                        Sta.PumpDispatcher()
                        sw.Stop()
                        scaleTimes.Add(sw.Elapsed.TotalMilliseconds)

                        host.LanguageCode = If(dark, "ru", "en")
                        host.UiCulture = New CultureInfo(host.LanguageCode)
                        sw.Restart()
                        host.RaiseLanguageChanged()
                        Sta.PumpDispatcher()
                        sw.Stop()
                        langTimes.Add(sw.Elapsed.TotalMilliseconds)
                    Next

                    themeTimes.Sort()
                    scaleTimes.Sort()
                    langTimes.Sort()
                    Assert.True(themeTimes(2) <= 100.0, $"Theme median {themeTimes(2):F1} ms > 100 ms")
                    Assert.True(scaleTimes(2) <= 150.0, $"Scale median {scaleTimes(2):F1} ms > 150 ms")
                    Assert.True(langTimes(2) <= 300.0, $"Lang median {langTimes(2):F1} ms > 300 ms")
                Finally
                    w.Close()
                End Try
            End Sub)
    End Sub

End Class
