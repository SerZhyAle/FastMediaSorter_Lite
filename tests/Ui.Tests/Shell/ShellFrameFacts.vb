Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Theme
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

End Class
