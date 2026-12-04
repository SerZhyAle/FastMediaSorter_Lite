Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class NoticeFacts

    <Fact>
    Public Sub Stack_places_bottom_up_ltr_and_rtl()
        Dim area As New Rect(0, 0, 1000, 800)
        Dim sizes As Size() = {New Size(200, 40), New Size(240, 50), New Size(180, 30)}

        Dim ltr = NoticePlacement.Stack(area, sizes, rightToLeft:=False, gap:=8, margin:=16)
        Assert.Equal(3, ltr.Length)
        Assert.Equal(1000 - 16 - 200, ltr(0).Left)
        Assert.Equal(800 - 16 - 40, ltr(0).Top)
        Assert.Equal(ltr(0).Top - 8 - 50, ltr(1).Top)
        Assert.Equal(ltr(1).Top - 8 - 30, ltr(2).Top)

        Dim rtl = NoticePlacement.Stack(area, sizes, rightToLeft:=True, gap:=8, margin:=16)
        Assert.Equal(16.0, rtl(0).Left)
        Assert.Equal(16.0, rtl(1).Left)
        Assert.Equal(16.0, rtl(2).Left)
    End Sub

    <Fact>
    Public Sub Clamp_moves_offscreen_rect_into_nearest_work_area()
        Dim areas As Rect() = {New Rect(0, 0, 1920, 1040)}
        Dim offscreen As New Rect(3200, 1500, 220, 40)
        Dim clamped = NoticePlacement.Clamp(offscreen, areas)
        Assert.True(clamped.Left >= 0 AndAlso clamped.Right <= 1920)
        Assert.True(clamped.Top >= 0 AndAlso clamped.Bottom <= 1040)
    End Sub

    <Fact>
    Public Sub More_than_two_commands_throws()
        Dim spec As New NoticeSpec("bad", NoticeKind.Toast, Function() "x") With {
            .Commands = {
                New KitCommand("c1", "1", Function(c) Task.CompletedTask),
                New KitCommand("c2", "2", Function(c) Task.CompletedTask),
                New KitCommand("c3", "3", Function(c) Task.CompletedTask)
            }
        }
        Assert.Throws(Of ArgumentException)(Sub()
                                                Dim unused = KitNotices.Show(spec)
                                            End Sub)
    End Sub

    <Fact>
    Public Sub Chip_height_scales_never_activates_runs_stop_and_toast_auto_dismisses()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                NoticeFixtures.Stopped = False

                ' Check chip height at 100% and 225%
                For Each factor As Double In {1.0, 2.25}
                    host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, factor))
                    Dim chipWin = KitNotices.Build(NoticeFixtures.OnAir(DateTime.Now), host)
                    Assert.False(chipWin.ShowActivated)
                    Assert.False(chipWin.Focusable)
                    Dim body = Assert.IsAssignableFrom(Of FrameworkElement)(chipWin.Content)
                    body.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
                    Assert.Equal(host.Metrics().ChipHeight, body.DesiredSize.Height, 1)
                    chipWin.Dispose()
                Next
                host.SetMetrics(KitMetrics.ForProfile(KitProfile.Compact, 1.0))

                ' Show chip, click stop -> sets Stopped and stays in KitNotices.Open; double dispose is safe
                Dim chip = KitNotices.Show(NoticeFixtures.OnAir(DateTime.Now))
                Try
                    Dim openChip = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "live-on-air")
                    ListTestHost.Pump(openChip.Dispatcher)
                    Dim btn = KitListBox.FindVisualChild(Of KitCommandButton)(openChip)
                    Assert.NotNull(btn)
                    btn.RaiseEvent(New RoutedEventArgs(Button.ClickEvent))
                    ListTestHost.Pump(openChip.Dispatcher)
                    Assert.True(NoticeFixtures.Stopped)
                    Assert.Contains(KitNotices.Open, Function(n) n.Spec.Id = "live-on-air")
                Finally
                    chip.Dispose()
                    chip.Dispose()
                End Try
                Assert.DoesNotContain(KitNotices.Open, Function(n) n.Spec.Id = "live-on-air")

                ' Short toast auto-dismisses within 300ms
                Dim quickSpec As New NoticeSpec("quick-toast", NoticeKind.Toast, Function() "Быстро") With {
                    .Timeout = TimeSpan.FromMilliseconds(100)
                }
                Dim toast = KitNotices.Show(quickSpec)
                Try
                    Dim openToast = Assert.Single(KitNotices.Open, Function(n) n.Spec.Id = "quick-toast")
                    ListTestHost.WaitFor(Task.Delay(350), openToast.Dispatcher)
                    Assert.DoesNotContain(KitNotices.Open, Function(n) n.Spec.Id = "quick-toast")
                Finally
                    toast.Dispose()
                End Try
            End Sub)
    End Sub

End Class
