Option Strict On

Imports System.Windows
Imports System.Windows.Automation.Peers
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures
Imports Ui.Tests.ShellTests
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RailHandleFacts

    Private Shared Function MakeTwoPageSpec(contextKey As String) As WindowSpec
        Dim p1 As New PageNode("p1", "Overview", "app.info") With {.Content = Function() New SettingsPage()}
        Dim p2 As New PageNode("p2", "Advanced", "content.folder") With {.Content = Function() New SettingsPage()}
        Dim tree As New NavTree With {
            .Sections = New NavSection() {
                New NavSection("s1", "Main") With {.Entries = New NavEntry() {p1, p2}}
            }
        }
        Return New WindowSpec("rail-resize-win", Function() "Shell", Function() tree) With {
            .Kind = WindowKind.Shell,
            .ContextKey = contextKey,
            .FirstPage = "p1",
            .MinWidth = 720,
            .MinHeight = 440
        }
    End Function

    Private Shared Sub ArrangeView(w As KitWindow, width As Double, height As Double)
        w.View.ApplyTemplate()
        w.View.Measure(New Size(width, height))
        w.View.Arrange(New Rect(0.0, 0.0, width, height))
        w.View.UpdateLayout()
    End Sub

    <Fact>
    Public Sub Handle_HasAccessiblePeerCursorProbeHintAndVisibilityByKindAndNarrowMode()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim shellSpec As WindowSpec = MakeTwoPageSpec("RailVisCtx")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {shellSpec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(shellSpec, host)
                ArrangeView(w, 1000.0, 640.0)

                Dim handle As RailHandle = w.View.RailHandleControl
                Assert.NotNull(handle)
                Assert.Equal(Visibility.Visible, handle.Visibility)
                Assert.True(handle.Focusable)
                Assert.Equal(Cursors.SizeWE, handle.Cursor)
                Assert.True((ProbeHint.GetAllow(handle) And (ProbeAllow.SmallTarget Or ProbeAllow.Overlap Or ProbeAllow.OffGrid)) =
                            (ProbeAllow.SmallTarget Or ProbeAllow.Overlap Or ProbeAllow.OffGrid))

                Dim peer = DirectCast(UIElementAutomationPeer.CreatePeerForElement(handle), RailHandlePeer)
                Assert.Equal(AutomationControlType.Thumb, peer.GetAutomationControlType())
                Assert.Equal("rail-handle", peer.GetAutomationId())
                Assert.Equal(NameOf(IKitRailStrings.RailResizeName), peer.GetName())

                ' Cue hidden at rest, visible while dragging
                handle.ApplyTemplate()
                Dim cue = TryCast(handle.Template.FindName("PART_Cue", handle), Border)
                Assert.NotNull(cue)
                Assert.Equal(Visibility.Collapsed, cue.Visibility)
                handle.BeginDrag()
                Assert.True(handle.IsDragging)
                Assert.Equal(Visibility.Visible, cue.Visibility)
                handle.CompleteDrag()
                Assert.False(handle.IsDragging)
                Assert.Equal(Visibility.Collapsed, cue.Visibility)
                ' Bare click without movement never records a choice
                Assert.Equal(0, w.UserRailWidthUnits)

                ' Narrow mode hides handle even while drawer is open
                ArrangeView(w, 640.0, 640.0)
                Assert.True(w.IsNarrowMode)
                Assert.Equal(Visibility.Collapsed, handle.Visibility)
                w.IsDrawerOpen = True
                w.View.UpdateLayout()
                Assert.Equal(Visibility.Collapsed, handle.Visibility)

                ' SinglePage and Canvas hide handle
                Dim singleSpec As New WindowSpec("single", Function() "Single", Function() New NavTree()) With {.Kind = WindowKind.SinglePage}
                Dim wSingle As New KitWindow(singleSpec, host)
                ArrangeView(wSingle, 1000.0, 640.0)
                Assert.Equal(Visibility.Collapsed, wSingle.View.RailHandleControl.Visibility)

                Dim canvasSpec As New WindowSpec("canvas", Function() "Canvas", Function() New NavTree()) With {.Kind = WindowKind.Canvas}
                Dim wCanvas As New KitWindow(canvasSpec, host)
                ArrangeView(wCanvas, 1000.0, 640.0)
                Assert.Equal(Visibility.Collapsed, wCanvas.View.RailHandleControl.Visibility)
            End Sub)
    End Sub

    <Fact>
    Public Sub PointerDrag_KeyboardArrows_RtlAndReset_RespectBoundsAndAllowPastRailMaxWidth()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                Dim spec As WindowSpec = MakeTwoPageSpec("RailOpsCtx")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
                Dim w As New KitWindow(spec, host)
                ArrangeView(w, 1000.0, 640.0)

                Dim derived As Double = w.DerivedRailWidth
                Dim handle As RailHandle = w.View.RailHandleControl

                ' Drag past RailMaxWidth (320) up to 400
                handle.BeginDrag()
                handle.MoveDrag(400.0 - derived)
                handle.CompleteDrag()
                Assert.Equal(400.0, w.View.RailWidth)
                Assert.Equal(400, w.UserRailWidthUnits)

                ' Drag far past half of 1000 -> clamped to 500
                handle.BeginDrag()
                handle.MoveDrag(500.0)
                handle.CompleteDrag()
                Assert.Equal(500.0, w.View.RailWidth)
                Assert.Equal(500, w.UserRailWidthUnits)

                ' Drag far below RailMinWidth (176) -> clamped to 176
                handle.BeginDrag()
                handle.MoveDrag(-450.0)
                handle.CompleteDrag()
                Assert.Equal(176.0, w.View.RailWidth)
                Assert.Equal(176, w.UserRailWidthUnits)

                ' LTR keyboard: Right widens by 16, Ctrl+Right widens by 64, Left narrows by 16
                Assert.True(handle.HandleKey(Key.Right, ModifierKeys.None))
                Assert.Equal(192.0, w.View.RailWidth)
                Assert.True(handle.HandleKey(Key.Right, ModifierKeys.Control))
                Assert.Equal(256.0, w.View.RailWidth)
                Assert.True(handle.HandleKey(Key.Left, ModifierKeys.None))
                Assert.Equal(240.0, w.View.RailWidth)

                ' RTL keyboard mirrors: Left widens, Right narrows
                handle.FlowDirection = FlowDirection.RightToLeft
                Assert.True(handle.HandleKey(Key.Left, ModifierKeys.None))
                Assert.Equal(256.0, w.View.RailWidth)
                Assert.True(handle.HandleKey(Key.Right, ModifierKeys.Control))
                Assert.Equal(192.0, w.View.RailWidth)

                ' Home restores derived width and clears stored choice
                Assert.True(handle.HandleKey(Key.Home, ModifierKeys.None))
                Assert.Equal(derived, w.View.RailWidth)
                Assert.Equal(0, w.UserRailWidthUnits)

                ' Drag again then double-click reset restores derived width
                handle.BeginDrag()
                handle.MoveDrag(120.0)
                handle.CompleteDrag()
                Assert.True(w.UserRailWidthUnits > 0)
                handle.InvokeReset()
                Assert.Equal(derived, w.View.RailWidth)
                Assert.Equal(0, w.UserRailWidthUnits)
            End Sub)
    End Sub

    <Fact>
    Public Sub Choice_PersistsPerWindow_AndSurvivesResizeDrawerScaleAndPageSwitch()
        Sta.Run(
            Sub()
                Dim host As New ShellFixtureHost()
                PageHost.RegisterBody(GetType(SettingsPage), Function(p, c, s, h) New StubPageBody(p, c))

                Dim spec1 As WindowSpec = MakeTwoPageSpec("RailPersistCtx")
                KitApp.EnsureForTest(host, New KitCatalog("test", New WindowSpec() {spec1}, Array.Empty(Of DialogScene)()))
                Dim w1 As New KitWindow(spec1, host) With {.Left = -32000}
                ArrangeView(w1, 1000.0, 640.0)

                Dim derived As Double = w1.DerivedRailWidth
                Dim handle As RailHandle = w1.View.RailHandleControl

                ' Set user choice to 400 logical units
                handle.BeginDrag()
                handle.MoveDrag(400.0 - derived)
                handle.CompleteDrag()
                Assert.Equal(400.0, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Shrink window to 800 -> shown clamped to 320 (800 - 480), choice stays 400
                ArrangeView(w1, 800.0, 640.0)
                Assert.Equal(320.0, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Shrink to narrow drawer (640 < 720) -> drawer keeps derived width, choice stays 400
                ArrangeView(w1, 640.0, 640.0)
                Assert.True(w1.IsNarrowMode)
                Assert.Equal(derived, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Grow back to 1000 -> user choice 400 returns
                ArrangeView(w1, 1000.0, 640.0)
                Assert.False(w1.IsNarrowMode)
                Assert.Equal(400.0, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Scale change to 1.5x carries logical units (400 * 1.5 = 600 on 1500px window) without overwriting 400
                host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.5))
                w1.ApplyScale()
                ArrangeView(w1, 1500.0, 900.0)
                Assert.Equal(600.0, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Back to 1.0x
                host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.0))
                w1.ApplyScale()
                ArrangeView(w1, 1000.0, 640.0)
                Assert.Equal(400.0, w1.View.RailWidth)

                ' Page switch never moves the rail or clears choice
                w1.Navigate("p2")
                Assert.Equal(400.0, w1.View.RailWidth)
                Assert.Equal(400, w1.UserRailWidthUnits)

                ' Flush persists to NavState and reopening restores it
                w1.Memory.Flush()
                Assert.Equal(400, host.NavStates("RailPersistCtx").RailWidthUnits)

                Dim w2 As New KitWindow(MakeTwoPageSpec("RailPersistCtx"), host)
                Assert.Equal(400, w2.UserRailWidthUnits)
                ArrangeView(w2, 1000.0, 640.0)
                Assert.Equal(400.0, w2.View.RailWidth)

                ' Different window context id keeps derived width
                Dim wOther As New KitWindow(MakeTwoPageSpec("OtherWindowCtx"), host)
                Assert.Equal(0, wOther.UserRailWidthUnits)
                ArrangeView(wOther, 1000.0, 640.0)
                Assert.Equal(wOther.DerivedRailWidth, wOther.View.RailWidth)
            End Sub)
    End Sub

End Class
