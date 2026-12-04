Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class ShellFrameFacts

    Private Shared Function MeasureShell(spec As WindowSpec, host As ShellFixtureHost) As KitWindow
        KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
        Dim w As New KitWindow(spec, host)
        w.View.ApplyTemplate()
        w.View.Measure(New Size(1000.0, 700.0))
        w.View.Arrange(New Rect(0.0, 0.0, 1000.0, 700.0))
        w.View.UpdateLayout()
        Return w
    End Function

    <Fact>
    Public Sub ShellKind_HasFivePartsAndDefaultRailWidth()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As New WindowSpec("frame-shell", Function() "Shell", Function() New NavTree()) With {
                    .Kind = WindowKind.Shell,
                    .MinWidth = 720,
                    .MinHeight = 440
                }
                Dim w As KitWindow = MeasureShell(spec, host)
                Assert.True(w.HasShell)
                Assert.NotNull(w.View)
                Dim treePane = TryCast(w.View.Template.FindName("PART_TreePane", w.View), Border)
                Dim headerBand = TryCast(w.View.Template.FindName("PART_HeaderBand", w.View), Border)
                Dim body = TryCast(w.View.Template.FindName("PART_Body", w.View), ContentPresenter)
                Dim search = TryCast(w.View.Template.FindName("PART_Search", w.View), ContentPresenter)
                Dim status = TryCast(w.View.Template.FindName("PART_Status", w.View), ContentPresenter)
                Assert.NotNull(treePane)
                Assert.NotNull(headerBand)
                Assert.NotNull(body)
                Assert.NotNull(search)
                Assert.NotNull(status)
                Assert.Equal(216.0, treePane.ActualWidth)
                Assert.Equal(720.0, w.MinWidth)
            End Sub)
    End Sub

    <Fact>
    Public Sub SinglePage_And_Canvas_HideTreeAndHeader()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim singleSpec As New WindowSpec("frame-single", Function() "Single", Function() New NavTree()) With {
                    .Kind = WindowKind.SinglePage
                }
                Dim wSingle As KitWindow = MeasureShell(singleSpec, host)
                Assert.True(wSingle.HasShell)
                Dim singleTree = TryCast(wSingle.View.Template.FindName("PART_TreePane", wSingle.View), Border)
                Dim singleHeader = TryCast(wSingle.View.Template.FindName("PART_HeaderBand", wSingle.View), Border)
                Assert.Equal(0.0, singleTree.ActualWidth)
                Assert.Equal(Visibility.Visible, singleHeader.Visibility)

                Dim canvasSpec As New WindowSpec("frame-canvas", Function() "Canvas", Function() New NavTree()) With {
                    .Kind = WindowKind.Canvas
                }
                Dim wCanvas As KitWindow = MeasureShell(canvasSpec, host)
                Assert.True(wCanvas.HasShell)
                Dim canvasTree = TryCast(wCanvas.View.Template.FindName("PART_TreePane", wCanvas.View), Border)
                Dim canvasHeader = TryCast(wCanvas.View.Template.FindName("PART_Header", wCanvas.View), ContentPresenter)
                Assert.Equal(0.0, canvasTree.ActualWidth)
                Assert.Equal(Visibility.Collapsed, canvasHeader.Visibility)
            End Sub)
    End Sub

    <Fact>
    Public Sub StatusNothing_CollapsesBand_And_ScaleAndRtlApply()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.75) With {.IsRightToLeft = True}
                Dim spec As New WindowSpec("frame-rtl", Function() "RTL", Function() New NavTree()) With {
                    .MinWidth = 720,
                    .MinHeight = 440
                }
                Dim w As KitWindow = MeasureShell(spec, host)
                w.View.Status = Nothing
                w.View.UpdateLayout()
                Dim statusBand = TryCast(w.View.Template.FindName("PART_StatusBand", w.View), Border)
                Assert.Equal(Visibility.Collapsed, statusBand.Visibility)
                Assert.Equal(1260.0, w.MinWidth)
                Assert.Equal(FlowDirection.RightToLeft, w.FlowDirection)
            End Sub)
    End Sub

    <Fact>
    Public Sub MetricResources_HasShellKeys()
        Dim compact = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
        Assert.Equal(32.0, CDbl(compact("Metric.HeadHeight")))
        Assert.Equal(216.0, CDbl(compact("Metric.RailDefaultWidth")))
        Assert.Equal(200.0, CDbl(compact("Metric.PurposeWrap")))

        Dim ordinary = MetricResources.Build(KitMetrics.ForProfile(KitProfile.Ordinary, 1.0))
        Assert.Equal(40.0, CDbl(ordinary("Metric.HeadHeight")))
    End Sub

    <Fact>
    Public Sub ScrollBar_uses_theme_roles_in_light_dark_and_high_contrast_and_keeps_geometry_and_rtl()
        Sta.Run(
            Sub()
                Dim palettes As KitPalette() = {
                    New KitPalette(False, False, HostTypeFacts.LightBaseColors()),
                    New KitPalette(True, False, HostTypeFacts.DarkBaseColors()),
                    New KitPalette(True, True, HostTypeFacts.DarkBaseColors())
                }

                Dim host As New ShellFixtureHost(dark:=False, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

                Dim sv As New ScrollViewer With {
                    .HorizontalScrollBarVisibility = ScrollBarVisibility.Visible,
                    .VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                    .Content = New Border With {.Width = 800.0, .Height = 800.0}
                }
                Dim win = ListTestHost.ShowElement(sv, 320.0, 240.0)
                Try
                    Dim vBar = TryCast(sv.Template.FindName("PART_VerticalScrollBar", sv), ScrollBar)
                    Dim hBar = TryCast(sv.Template.FindName("PART_HorizontalScrollBar", sv), ScrollBar)
                    Assert.NotNull(vBar)
                    Assert.NotNull(hBar)

                    Assert.Equal(16.0, vBar.ActualWidth)
                    Assert.Equal(16.0, hBar.ActualHeight)

                    Dim vTrackBorder = TryCast(vBar.Template.FindName("PART_TrackBorder", vBar), Border)
                    Dim vTrack = TryCast(vBar.Template.FindName("PART_Track", vBar), Track)
                    Dim vThumb = TryCast(vBar.Template.FindName("PART_Thumb", vBar), Thumb)
                    Dim vLineUp = TryCast(vBar.Template.FindName("PART_LineUpButton", vBar), RepeatButton)
                    Dim vLineDown = TryCast(vBar.Template.FindName("PART_LineDownButton", vBar), RepeatButton)
                    Dim vPageUp = TryCast(vBar.Template.FindName("PART_PageUpButton", vBar), RepeatButton)
                    Dim vPageDown = TryCast(vBar.Template.FindName("PART_PageDownButton", vBar), RepeatButton)
                    Assert.NotNull(vTrackBorder)
                    Assert.NotNull(vTrack)
                    Assert.True(vTrack.IsDirectionReversed)
                    Assert.NotNull(vThumb)
                    Assert.Equal(16.0, vThumb.MinHeight)
                    Assert.NotNull(vLineUp)
                    Assert.NotNull(vLineDown)
                    Assert.Equal(16.0, vLineUp.ActualHeight)
                    Assert.Equal(16.0, vLineDown.ActualHeight)
                    Assert.NotNull(vPageUp)
                    Assert.NotNull(vPageDown)

                    Dim hTrackBorder = TryCast(hBar.Template.FindName("PART_TrackBorder", hBar), Border)
                    Dim hTrack = TryCast(hBar.Template.FindName("PART_Track", hBar), Track)
                    Dim hThumb = TryCast(hBar.Template.FindName("PART_Thumb", hBar), Thumb)
                    Dim hLineLeft = TryCast(hBar.Template.FindName("PART_LineLeftButton", hBar), RepeatButton)
                    Dim hLineRight = TryCast(hBar.Template.FindName("PART_LineRightButton", hBar), RepeatButton)
                    Dim hPageLeft = TryCast(hBar.Template.FindName("PART_PageLeftButton", hBar), RepeatButton)
                    Dim hPageRight = TryCast(hBar.Template.FindName("PART_PageRightButton", hBar), RepeatButton)
                    Assert.NotNull(hTrackBorder)
                    Assert.NotNull(hTrack)
                    Assert.False(hTrack.IsDirectionReversed)
                    Assert.NotNull(hThumb)
                    Assert.Equal(16.0, hThumb.MinWidth)
                    Assert.NotNull(hLineLeft)
                    Assert.NotNull(hLineRight)
                    Assert.Equal(16.0, hLineLeft.ActualWidth)
                    Assert.Equal(16.0, hLineRight.ActualWidth)
                    Assert.NotNull(hPageLeft)
                    Assert.NotNull(hPageRight)

                    For Each pal As KitPalette In palettes
                        host.SetPalette(pal)
                        host.IsHighContrast = pal.IsHighContrast
                        host.RaiseThemeChanged()
                        ListTestHost.Pump(win.Dispatcher)

                        vBar.IsEnabled = True
                        ListTestHost.Pump(win.Dispatcher)
                        Assert.Same(vBar.TryFindResource("Theme.SurfaceSunken"), vTrackBorder.Background)
                        Assert.Same(vBar.TryFindResource("Theme.BorderDim"), vTrackBorder.BorderBrush)
                        Assert.Same(vBar.TryFindResource("Theme.Control"), vThumb.Background)
                        Assert.Same(vBar.TryFindResource("Theme.Border"), vThumb.BorderBrush)
                        Assert.Same(vBar.TryFindResource("Theme.Control"), vLineUp.Background)
                        Assert.Same(vBar.TryFindResource("Theme.TextMuted"), vLineUp.Foreground)
                        Assert.Same(vBar.TryFindResource("Theme.BorderDim"), vLineUp.BorderBrush)
                        Assert.Same(hBar.TryFindResource("Theme.SurfaceSunken"), hTrackBorder.Background)
                        Assert.Same(hBar.TryFindResource("Theme.Control"), hThumb.Background)
                        Assert.Same(hBar.TryFindResource("Theme.Control"), hLineLeft.Background)

                        vBar.IsEnabled = False
                        ListTestHost.Pump(win.Dispatcher)
                        Assert.Same(vBar.TryFindResource("Theme.SurfaceWindow"), vBar.Background)
                        Assert.Same(vBar.TryFindResource("Theme.TextDisabled"), vBar.Foreground)
                        Assert.Same(vBar.TryFindResource("Theme.TextDisabled"), vLineUp.Foreground)
                        vBar.IsEnabled = True
                    Next

                    sv.FlowDirection = FlowDirection.LeftToRight
                    ListTestHost.Pump(win.Dispatcher)
                    Dim ltrVBarX As Double = vBar.TranslatePoint(New Point(0, 0), win).X
                    Dim ltrLeftX As Double = hLineLeft.TranslatePoint(New Point(0, 0), win).X
                    Dim ltrRightX As Double = hLineRight.TranslatePoint(New Point(0, 0), win).X
                    Assert.True(ltrVBarX > win.ActualWidth / 2.0, $"Expected LTR vertical ScrollBar on right (x={ltrVBarX}, w={win.ActualWidth}).")
                    Assert.True(ltrLeftX < ltrRightX, $"Expected LTR line-left before line-right ({ltrLeftX} < {ltrRightX}).")

                    sv.FlowDirection = FlowDirection.RightToLeft
                    ListTestHost.Pump(win.Dispatcher)
                    Dim rtlVBarX As Double = vBar.TranslatePoint(New Point(0, 0), win).X
                    Dim rtlLeftX As Double = hLineLeft.TranslatePoint(New Point(0, 0), win).X
                    Dim rtlRightX As Double = hLineRight.TranslatePoint(New Point(0, 0), win).X
                    Assert.True(rtlVBarX < win.ActualWidth / 2.0, $"Expected RTL vertical ScrollBar on left (x={rtlVBarX}, w={win.ActualWidth}).")
                    Assert.True(rtlLeftX > rtlRightX, $"Expected RTL line-left mirrored after line-right ({rtlLeftX} > {rtlRightX}).")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

End Class
