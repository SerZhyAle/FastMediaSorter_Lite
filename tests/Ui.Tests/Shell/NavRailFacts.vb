Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NavRailFacts

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Identity_ink_keeps_contrast_on_each_fill_and_respects_high_contrast(dark As Boolean)
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost(dark:=dark)
                Dim palette = host.Palette()
                host.IdentityInks("low") = palette.ColorOf("SurfaceRaised")
                Dim page As New PageNode("folders", "Folders", "content.folder") With {.IdentityInk = "low"}
                Dim row As New NavRailRow(RailRowKind.Page, page.Id, page.Caption) With {.Entry = page}
                Dim rail As New NavRail With {.IdentityHost = host}
                rail.SetRows({row})

                Assert.True(KitPalette.Contrast(DirectCast(row.IdentityGlyphInk, SolidColorBrush).Color,
                                                palette.ColorOf("SurfaceRaised")) >= 3.0)
                Assert.True(KitPalette.Contrast(DirectCast(row.HoveredIdentityGlyphInk, SolidColorBrush).Color,
                                                palette.ColorOf("ControlHover")) >= 3.0)
                Assert.True(KitPalette.Contrast(DirectCast(row.SelectedIdentityGlyphInk, SolidColorBrush).Color,
                                                palette.ColorOf("SelectionFill")) >= 3.0)

                host.IsHighContrast = True
                rail.RefreshIdentityInks()
                Assert.Null(row.IdentityGlyphInk)
                Assert.Null(row.HoveredIdentityGlyphInk)
                Assert.Null(row.SelectedIdentityGlyphInk)
            End Sub)
    End Sub

    Private Shared Sub PumpFor(ms As Integer)
        Dim stopAt As Long = Environment.TickCount64 + ms
        While Environment.TickCount64 < stopAt
            Sta.PumpDispatcher()
            System.Threading.Thread.Sleep(10)
        End While
    End Sub

    Private Shared Function RenderElement(el As FrameworkElement) As Byte()
        Dim w As Integer = Math.Max(1, CInt(Math.Ceiling(el.ActualWidth)))
        Dim h As Integer = Math.Max(1, CInt(Math.Ceiling(el.ActualHeight)))
        Dim bmp As New RenderTargetBitmap(w, h, 96.0, 96.0, PixelFormats.Pbgra32)
        bmp.Render(el)
        Dim pixels(w * h * 4 - 1) As Byte
        bmp.CopyPixels(pixels, w * 4, 0)
        Return pixels
    End Function

    Private Shared Function Distance(a As Color, b As Color) As Integer
        Return Math.Abs(CInt(a.R) - CInt(b.R)) + Math.Abs(CInt(a.G) - CInt(b.G)) + Math.Abs(CInt(a.B) - CInt(b.B))
    End Function

    Private Shared Function PixelAt(pixels As Byte(), width As Integer, x As Integer, y As Integer) As Color
        Dim idx As Integer = (y * width + x) * 4
        Return Color.FromArgb(pixels(idx + 3), pixels(idx + 2), pixels(idx + 1), pixels(idx))
    End Function

    <Fact>
    Public Sub Template_HasNoSelectionOrActivationTrigger()
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim xaml As String = File.ReadAllText(Path.Combine(root, "src", "UiKit", "Themes", "Generic.xaml"))
        Dim startIdx As Integer = xaml.IndexOf("<!-- 02-B begin: NavRailItem -->", StringComparison.Ordinal)
        Dim endIdx As Integer = xaml.IndexOf("<!-- 02-B end: NavRailItem -->", StringComparison.Ordinal)
        Assert.True(startIdx >= 0 AndAlso endIdx > startIdx, "NavRailItem region markers missing.")
        Dim region As String = xaml.Substring(startIdx, endIdx - startIdx)
        For Each forbidden As String In {"IsSelected", "IsSelectionActive", "IsKeyboardFocusWithin", "IsActive"}
            Assert.DoesNotContain(forbidden, region, StringComparison.Ordinal)
        Next
    End Sub

    ' A UI form check: it needs a window it can bring to the foreground, which a run behind another program cannot do.
    <Fact>
    <Trait("Kind", "UiForm")>
    <Trait("Form", "NavRail")>
    Public Sub K1_OpenRowIsPixelIdentical()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim rail As New NavRail()
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Page, "overview", "Overview") With {.Glyph = "app.info"},
                    New NavRailRow(RailRowKind.Page, "folders", "Folders") With {.Glyph = "content.folder"}
                }
                rail.SetRows(rows)
                rail.OpenPageId = "overview"

                Dim tb As New TextBox()
                Dim panel As New DockPanel()
                DockPanel.SetDock(tb, Dock.Bottom)
                panel.Children.Add(tb)
                panel.Children.Add(rail)

                Dim win1 As New Window With {
                    .WindowStyle = WindowStyle.None,
                    .ShowInTaskbar = False,
                    .Left = -32000,
                    .Top = 0,
                    .Width = 240,
                    .Height = 200,
                    .Content = panel
                }
                Dim win2 As New Window With {
                    .WindowStyle = WindowStyle.None,
                    .ShowInTaskbar = False,
                    .Left = -32000,
                    .Top = 220,
                    .Width = 100,
                    .Height = 100
                }
                Try
                    win1.Show()
                    Sta.PumpDispatcher()
                    If Not win1.Activate() Then
                        Assert.Fail("K1: no interactive desktop (Activate returned False)")
                    End If
                    tb.Focus()
                    Sta.PumpDispatcher()

                    Dim item As NavRailItem = TryCast(rail.ItemContainerGenerator.ContainerFromItem(rows(0)), NavRailItem)
                    Assert.NotNull(item)
                    Dim w As Integer = Math.Max(1, CInt(Math.Ceiling(item.ActualWidth)))
                    Dim b1 As Byte() = RenderElement(item)
                    Dim expectedFill As Color = host.Palette().ColorOf("SelectionFill")
                    Dim sampleX As Integer = CInt(host.Metrics().RailInset) + 1
                    Dim px1 As Color = PixelAt(b1, w, sampleX, 1)
                    If px1.A = 0 AndAlso px1.R = 0 AndAlso px1.G = 0 AndAlso px1.B = 0 Then
                        Assert.Fail("K1: no interactive desktop (WPF RenderTargetBitmap blank in disconnected session)")
                    End If
                    Assert.Equal(expectedFill, px1)

                    win2.Show()
                    win2.Activate()
                    Sta.PumpDispatcher()
                    Dim b2 As Byte() = RenderElement(item)
                    Assert.Equal(b1, b2)

                    Keyboard.ClearFocus()
                    Sta.PumpDispatcher()
                    Dim b3 As Byte() = RenderElement(item)
                    Assert.Equal(b1, b3)
                Finally
                    win2.Close()
                    win1.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub OpenRow_WithFocus_AddsOnlyTheRectangle()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim rail As New NavRail()
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Page, "overview", "Overview") With {.Glyph = "app.info"}
                }
                rail.SetRows(rows)
                rail.OpenPageId = "overview"

                Dim win As New Window With {
                    .WindowStyle = WindowStyle.None,
                    .ShowInTaskbar = False,
                    .Left = -32000,
                    .Top = 0,
                    .Width = 240,
                    .Height = 120,
                    .Content = rail
                }
                Try
                    win.Show()
                    Sta.PumpDispatcher()
                    Dim item As NavRailItem = TryCast(rail.ItemContainerGenerator.ContainerFromItem(rows(0)), NavRailItem)
                    Assert.NotNull(item)
                    item.Focus()
                    Sta.PumpDispatcher()

                    Dim w As Integer = Math.Max(1, CInt(Math.Ceiling(item.ActualWidth)))
                    Dim h As Integer = Math.Max(1, CInt(Math.Ceiling(item.ActualHeight)))
                    Dim b As Byte() = RenderElement(item)
                    Dim sampleX As Integer = CInt(host.Metrics().RailInset + host.Metrics().Glyph) + 1
                    Dim px As Color = PixelAt(b, w, sampleX, h \ 2)
                    If px.A = 0 AndAlso px.R = 0 AndAlso px.G = 0 AndAlso px.B = 0 Then
                        Assert.Fail("OpenRow_WithFocus_AddsOnlyTheRectangle: no interactive desktop")
                    End If
                    Dim expectedFill As Color = host.Palette().ColorOf("SelectionFill")
                    Assert.Equal(expectedFill, px)
                    Assert.Equal(expectedFill, PixelAt(b, w, CInt(host.Metrics().RailInset) + 1, 1))
                    Dim focusInset As Integer = CInt(host.Metrics().Hair2)
                    ' Layout rounds to the pixels of the screen, the bitmap is drawn at 96 DPI: on a scaled screen the
                    ' corner of the rectangle is anti-aliased, so it is near the ink rather than equal to it.
                    Dim corner As Color = PixelAt(b, w, focusInset, focusInset)
                    Dim ink As Color = host.Palette().ColorOf("SelectionInk")
                    Assert.True(Distance(corner, ink) * 4 < Distance(corner, expectedFill),
                                $"The focus rectangle is missing: corner {corner}, ink {ink}, fill {expectedFill}")
                Finally
                    win.Close()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub KeyBurst_ReportsOnePage()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim rail As New NavRail With {.CoalesceDelay = TimeSpan.FromMilliseconds(50)}
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Page, "p1", "P1") With {.Glyph = "app.info"},
                    New NavRailRow(RailRowKind.Page, "p2", "P2") With {.Glyph = "app.info"},
                    New NavRailRow(RailRowKind.Page, "p3", "P3") With {.Glyph = "app.info"}
                }
                rail.SetRows(rows)
                Dim requested As New List(Of String)()
                AddHandler rail.PageRequested, Sub(s, e) requested.Add(e.Row.Id)

                rail.SelectedIndex = 0
                rail.SelectedIndex = 1
                rail.SelectedIndex = 2
                Assert.Equal("p3", rail.OpenPageId)
                PumpFor(200)
                Assert.Single(requested)
                Assert.Equal("p3", requested(0))
            End Sub)
    End Sub

    <Fact>
    Public Sub JumpRow_TakesTheCursorNotTheMark()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim rail As New NavRail With {.CoalesceDelay = TimeSpan.FromMilliseconds(30)}
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Page, "p1", "P1") With {.Glyph = "app.info"},
                    New NavRailRow(RailRowKind.Jump, "j1", "Jump") With {.Glyph = "app.schedule"}
                }
                rail.SetRows(rows)
                rail.OpenPageId = "p1"
                Dim pageEvents As Integer = 0
                Dim jumpEvents As Integer = 0
                AddHandler rail.PageRequested, Sub(s, e) pageEvents += 1
                AddHandler rail.JumpRequested, Sub(s, e) jumpEvents += 1

                rail.SelectedItem = rows(1)
                PumpFor(100)
                Assert.Equal("p1", rail.OpenPageId)
                Assert.Equal(0, pageEvents)
                Assert.Equal(0, jumpEvents)
            End Sub)
    End Sub

    <Fact>
    Public Sub Activate_Jump_ReportsOnce()
        Sta.Run(
            Sub()
                Dim rail As New NavRail()
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Page, "p1", "P1") With {.Glyph = "app.info"},
                    New NavRailRow(RailRowKind.Jump, "j1", "Jump") With {.Glyph = "app.schedule"}
                }
                rail.SetRows(rows)
                rail.OpenPageId = "p1"
                Dim jumps As Integer = 0
                AddHandler rail.JumpRequested, Sub(s, e) jumps += 1

                rail.Activate(rows(1))
                Assert.Equal(1, jumps)
                Assert.Equal("p1", rail.OpenPageId)
            End Sub)
    End Sub

    <Fact>
    Public Sub StaticHeading_IsStepped()
        Sta.Run(
            Sub()
                Dim rail As New NavRail()
                Dim rows As NavRailRow() = {
                    New NavRailRow(RailRowKind.Heading, "h1", "Head") With {.IsCollapsible = False},
                    New NavRailRow(RailRowKind.Page, "p1", "P1") With {.Glyph = "app.info"}
                }
                rail.SetRows(rows)
                rail.SelectedItem = rows(0)
                Assert.Same(rows(1), rail.SelectedItem)
            End Sub)
    End Sub

    <Fact>
    Public Sub CollapsibleHeading_SelectsWithoutChangingOpenPage_And_Toggles()
        Sta.Run(
            Sub()
                Dim rail As New NavRail()
                Dim heading = New NavRailRow(RailRowKind.Heading, "h1", "Head") With {.IsCollapsible = True, .IsExpanded = True}
                Dim p1 = New NavRailRow(RailRowKind.Page, "p1", "P1") With {.Glyph = "app.info", .SectionId = "h1", .IsIndented = True}
                rail.SetRows(New NavRailRow() {heading, p1})
                rail.OpenPageId = "p1"

                Dim toggles As Integer = 0
                Dim expandArgs As NavRailSectionExpandEventArgs = Nothing
                AddHandler rail.SectionToggleRequested, Sub(s, e) toggles += 1
                AddHandler rail.SectionExpandRequested, Sub(s, e) expandArgs = e

                rail.SelectedItem = heading
                Assert.Same(heading, rail.SelectedItem)
                Assert.Equal("p1", rail.OpenPageId)

                rail.Activate(heading)
                Assert.Equal(1, toggles)

                rail.RequestSectionExpanded(heading, False)
                Assert.NotNull(expandArgs)
                Assert.False(expandArgs.Expanded)

                ' Collapsing a section while its child had focus moves selection to the heading.
                rail.SelectedItem = p1
                Dim collapsedHeading = New NavRailRow(RailRowKind.Heading, "h1", "Head") With {.IsCollapsible = True, .IsExpanded = False}
                rail.SetRows(New NavRailRow() {collapsedHeading})
                Assert.Same(collapsedHeading, rail.SelectedItem)
            End Sub)
    End Sub

    <Fact>
    Public Sub SetRows_KeepsTheMark()
        Sta.Run(
            Sub()
                Dim rail As New NavRail()
                Dim r1 As NavRailRow() = {New NavRailRow(RailRowKind.Page, "folders", "Folders") With {.Glyph = "content.folder"}}
                rail.SetRows(r1)
                rail.OpenPageId = "folders"

                Dim r2 As NavRailRow() = {New NavRailRow(RailRowKind.Page, "folders", "Folders 2") With {.Glyph = "content.folder"}}
                rail.SetRows(r2)
                Assert.True(r2(0).IsOpen)
            End Sub)
    End Sub

    ''' <summary>SETTINGS-NAVIGATION 2.8 item X: a folded section that holds the open page says so by a mark of
    ''' its own; the heading is neither open nor selected by it, and unfolding the section takes the mark away.</summary>
    <Fact>
    Public Sub FoldedHeading_HoldingTheOpenPage_CarriesItsOwnMark()
        Sta.Run(
            Sub()
                Dim tree As New NavTree With {
                    .Sections = New NavSection() {
                        New NavSection("a", "A") With {.Entries = New NavEntry() {New PageNode("p1", "P1", "app.info")}},
                        New NavSection("b", "B") With {.Entries = New NavEntry() {New PageNode("p2", "P2", "app.info")}}
                    }
                }
                Dim folded = NavRailBuilder.Build(tree, Nothing, Nothing, Nothing, Function(id) False)
                Dim headingA = folded.First(Function(r) r.Id = "a")
                Dim headingB = folded.First(Function(r) r.Id = "b")

                Dim rail As New NavRail()
                rail.SetRows(folded)
                rail.OpenPageId = "p1"
                Assert.True(headingA.HoldsOpenPage)
                Assert.False(headingB.HoldsOpenPage)
                Assert.False(headingA.IsOpen)
                Assert.NotSame(headingA, rail.SelectedItem)

                rail.OpenPageId = "p2"
                Assert.False(headingA.HoldsOpenPage)
                Assert.True(headingB.HoldsOpenPage)

                Dim unfolded = NavRailBuilder.Build(tree, Nothing, Nothing, Nothing, Function(id) True)
                rail.SetRows(unfolded)
                Assert.All(unfolded, Sub(r) Assert.False(r.HoldsOpenPage))
                Assert.True(unfolded.First(Function(r) r.Id = "p2").IsOpen)
            End Sub)
    End Sub

    ''' <summary>SETTINGS-NAVIGATION 2.8 item T: the triangle of a folded section points to the reading end.</summary>
    <Fact>
    Public Sub FoldedMarker_PointsToTheReadingEnd()
        Sta.Run(
            Sub()
                For Each direction In {FlowDirection.LeftToRight, FlowDirection.RightToLeft}
                    Dim host As New Grid With {.FlowDirection = direction}
                    Dim marker As New Sza.UiKit.Glyphs.KitGlyph()
                    host.Children.Add(marker)
                    DisclosureMarker.SetIsExpanded(marker, True)
                    DisclosureMarker.SetIsExpanded(marker, False)
                    Dim expected As Double = If(direction = FlowDirection.RightToLeft, 90.0, -90.0)
                    Assert.Equal(expected, DirectCast(marker.RenderTransform, RotateTransform).Angle)
                Next
            End Sub)
    End Sub

    <Fact>
    Public Sub HitRow_DetailText_JoinsPageAndGroup()
        Dim both = New NavRailRow(RailRowKind.Hit, "hit.p.r", "Caption") With {
            .DetailPage = "Explorer context menu",
            .DetailGroup = "General"
        }
        Assert.Equal("Explorer context menu " & ChrW(&HB7) & " General", both.DetailText)

        Dim pageOnly = New NavRailRow(RailRowKind.Hit, "hit.p", "Caption") With {.DetailPage = "PDF"}
        Assert.Equal("PDF", pageOnly.DetailText)

        Dim groupOnly = New NavRailRow(RailRowKind.Hit, "hit.g", "Caption") With {.DetailGroup = "General"}
        Assert.Equal("General", groupOnly.DetailText)

        Dim empty = New NavRailRow(RailRowKind.Hit, "hit.e", "Caption")
        Assert.Equal("", empty.DetailText)

        Dim sameExact = New NavRailRow(RailRowKind.Hit, "hit.same", "Caption") With {
            .DetailPage = "Сервер обмена",
            .DetailGroup = "Сервер обмена"
        }
        Assert.Equal("Сервер обмена", sameExact.DetailText)

        Dim sameCaseAndSpace = New NavRailRow(RailRowKind.Hit, "hit.same.ci", "Caption") With {
            .DetailPage = "Воспроизведение ",
            .DetailGroup = " воспроизведение"
        }
        Assert.Equal("Воспроизведение", sameCaseAndSpace.DetailText)
    End Sub

    <Theory>
    <InlineData(FlowDirection.LeftToRight)>
    <InlineData(FlowDirection.RightToLeft)>
    Public Sub HitRow_DetailLine_WrapsWithinRailWidth(direction As FlowDirection)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=True, factor:=1.0)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim rail As New NavRail With {
                    .FlowDirection = direction,
                    .Width = 200.0
                }
                Dim hitRow = New NavRailRow(RailRowKind.Hit, "hit.explorer.open", "Open document or text in viewer") With {
                    .Glyph = "app.info",
                    .DetailPage = "Explorer context menu",
                    .DetailGroup = "Companion programs and actions"
                }
                Dim shortRow = New NavRailRow(RailRowKind.Hit, "hit.pdf", "PDF") With {
                    .Glyph = "app.info",
                    .DetailPage = "PDF"
                }
                rail.SetRows(New NavRailRow() {hitRow, shortRow})
                ' A control built in code takes its theme style only once it has a parent.
                Dim hostBox As New Border With {.Child = rail}
                rail.ApplyTemplate()
                hostBox.Measure(New Size(200.0, 400.0))
                hostBox.Arrange(New Rect(0.0, 0.0, 200.0, 400.0))
                hostBox.UpdateLayout()
                Sta.PumpDispatcher()
                hostBox.Measure(New Size(200.0, 400.0))
                hostBox.Arrange(New Rect(0.0, 0.0, 200.0, 400.0))
                hostBox.UpdateLayout()

                Dim longItem = TryCast(rail.ItemContainerGenerator.ContainerFromItem(hitRow), NavRailItem)
                Dim shortItem = TryCast(rail.ItemContainerGenerator.ContainerFromItem(shortRow), NavRailItem)
                Assert.NotNull(longItem)
                Assert.NotNull(shortItem)

                Dim longDetail = FindNamedChild(Of TextBlock)(longItem, "DetailPanel")
                Dim shortDetail = FindNamedChild(Of TextBlock)(shortItem, "DetailPanel")
                Assert.NotNull(longDetail)
                Assert.NotNull(shortDetail)
                Assert.Equal(TextWrapping.Wrap, longDetail.TextWrapping)
                Assert.Equal(hitRow.DetailText, Sza.UiKit.Host.KitBidi.ShownText(longDetail))
                Assert.True(longDetail.ActualWidth > 0.0 AndAlso longDetail.ActualWidth < 200.0)
                Assert.True(longDetail.ActualHeight > shortDetail.ActualHeight * 1.4,
                            $"Expected wrapped detail height ({longDetail.ActualHeight:F1}) to exceed single line ({shortDetail.ActualHeight:F1}).")
            End Sub)
    End Sub

    <Theory>
    <InlineData(FlowDirection.LeftToRight, 1.0)>
    <InlineData(FlowDirection.LeftToRight, 1.75)>
    <InlineData(FlowDirection.RightToLeft, 1.0)>
    <InlineData(FlowDirection.RightToLeft, 1.75)>
    Public Sub JumpRow_BadgeSitsInsideJumpFrame_LtrAndRtl_At100And175(direction As FlowDirection, factor As Double)
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost(dark:=False, factor:=factor)
                KitApp.EnsureForTest(host, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim metrics = host.Metrics()
                Dim rail As New NavRail With {
                    .FlowDirection = direction
                }
                Dim hostBox As New Border With {
                    .FlowDirection = FlowDirection.LeftToRight,
                    .Child = rail
                }
                Dim countJump = New NavRailRow(RailRowKind.Jump, "jump-scheduled", "Операции по расписанию") With {
                    .Glyph = "app.schedule",
                    .Badge = "16"
                }
                Dim alertJump = New NavRailRow(RailRowKind.Jump, "jump-exchange", "Сервер обмена") With {
                    .Glyph = "source.exchange-server",
                    .Badge = "!",
                    .BadgeTone = Tone.Warning
                }
                Dim rows As NavRailRow() = {countJump, alertJump}
                rail.SetRows(rows)
                rail.ApplyTemplate()
                Dim width As Double = ShellRules.RailWidth(rail.MeasureWidest(rows), metrics)
                rail.Width = width
                hostBox.Measure(New Size(width, 400.0))
                hostBox.Arrange(New Rect(0.0, 0.0, width, 400.0))
                hostBox.UpdateLayout()
                Sta.PumpDispatcher()
                hostBox.Measure(New Size(width, 400.0))
                hostBox.Arrange(New Rect(0.0, 0.0, width, 400.0))
                hostBox.UpdateLayout()

                For Each row As NavRailRow In rows
                    AssertJumpBadgeInsideFrame(hostBox, rail, row, direction, metrics)
                Next

                ' Narrow width forces caption wrapping; the badge must still keep its gap and stay inside PART_JumpFrame.
                rail.Width = metrics.RailMinWidth
                hostBox.Measure(New Size(metrics.RailMinWidth, 400.0))
                hostBox.Arrange(New Rect(0.0, 0.0, metrics.RailMinWidth, 400.0))
                hostBox.UpdateLayout()
                AssertJumpBadgeInsideFrame(hostBox, rail, countJump, direction, metrics)
            End Sub)
    End Sub

    Private Shared Sub AssertJumpBadgeInsideFrame(root As Visual, rail As NavRail, row As NavRailRow, direction As FlowDirection, metrics As Sza.UiKit.Host.KitMetrics)
        Dim item = TryCast(rail.ItemContainerGenerator.ContainerFromItem(row), NavRailItem)
        Assert.NotNull(item)
        Dim frame = FindNamedChild(Of Border)(item, "PART_JumpFrame")
        Dim badge = FindNamedChild(Of TextBlock)(item, "BadgeText")
        Dim caption = FindNamedChild(Of TextBlock)(item, "CaptionText")
        Assert.NotNull(frame)
        Assert.NotNull(badge)
        Assert.NotNull(caption)
        Assert.Equal(Visibility.Visible, frame.Visibility)
        Assert.Equal(Visibility.Visible, badge.Visibility)
        Assert.True(badge.ActualWidth > 0.0 AndAlso badge.ActualHeight > 0.0)

        Dim frameRect As Rect = frame.TransformToAncestor(root).TransformBounds(New Rect(0.0, 0.0, frame.ActualWidth, frame.ActualHeight))
        Dim bt As Thickness = frame.BorderThickness
        Dim innerRect As New Rect(frameRect.Left + bt.Left,
                                  frameRect.Top + bt.Top,
                                  Math.Max(0.0, frameRect.Width - bt.Left - bt.Right),
                                  Math.Max(0.0, frameRect.Height - bt.Top - bt.Bottom))
        Dim badgeRect As Rect = badge.TransformToAncestor(root).TransformBounds(New Rect(0.0, 0.0, badge.ActualWidth, badge.ActualHeight))
        Dim captionRect As Rect = caption.TransformToAncestor(root).TransformBounds(New Rect(0.0, 0.0, caption.ActualWidth, caption.ActualHeight))

        Const tol As Double = 0.5
        Assert.True(badgeRect.Top >= innerRect.Top - tol, $"Badge top {badgeRect.Top:F2} clipped against frame inner top {innerRect.Top:F2}.")
        Assert.True(badgeRect.Bottom <= innerRect.Bottom + tol, $"Badge bottom {badgeRect.Bottom:F2} clipped against frame inner bottom {innerRect.Bottom:F2}.")

        If direction = FlowDirection.LeftToRight Then
            Dim endInset As Double = innerRect.Right - badgeRect.Right
            Assert.True(Math.Abs(endInset - metrics.RailInset) <= tol,
                        $"LTR end inset {endInset:F2} differed from RailInset {metrics.RailInset:F2}.")
            Assert.True(badgeRect.Left >= captionRect.Right + metrics.GroupGap - tol,
                        $"LTR badge left {badgeRect.Left:F2} overlapped caption right {captionRect.Right:F2}.")
        Else
            Dim endInset As Double = badgeRect.Left - innerRect.Left
            Assert.True(Math.Abs(endInset - metrics.RailInset) <= tol,
                        $"RTL end inset {endInset:F2} differed from RailInset {metrics.RailInset:F2}.")
            Assert.True(captionRect.Left >= badgeRect.Right + metrics.GroupGap - tol,
                        $"RTL caption left {captionRect.Left:F2} overlapped badge right {badgeRect.Right:F2}.")
        End If
    End Sub

    Private Shared Function FindNamedChild(Of T As FrameworkElement)(root As DependencyObject, name As String) As T
        If root Is Nothing Then Return Nothing
        Dim n As Integer = VisualTreeHelper.GetChildrenCount(root)
        For i As Integer = 0 To n - 1
            Dim child = VisualTreeHelper.GetChild(root, i)
            Dim typed = TryCast(child, T)
            If typed IsNot Nothing AndAlso String.Equals(typed.Name, name, StringComparison.Ordinal) Then
                Return typed
            End If
            Dim nested = FindNamedChild(Of T)(child, name)
            If nested IsNot Nothing Then Return nested
        Next
        Return Nothing
    End Function

End Class
