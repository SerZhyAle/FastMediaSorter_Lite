#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' APP-BEHAVIOUR rule 10 - the arithmetic half (028_SPECIFICATION_CONTRACT_SYNC_DESKTOP_APP_UX.md
''' Ф-2, §5 item 7). Both failures it prevents are invisible until they happen to a user: a
''' window that has forgotten its size because it was closed maximized, and one that opens
''' on a monitor that is no longer there.
''' </summary>
Public Class WindowPlacementTests

    Private Shared ReadOnly Primary As New Rectangle(0, 0, 1920, 1040)
    Private Shared ReadOnly LeftOfPrimary As New Rectangle(-1280, 0, 1280, 984)

    <Fact>
    Public Sub A_maximized_window_never_overwrites_the_normal_rectangle()
        Dim normal As New Rectangle(100, 120, 900, 700)
        Dim screenRect As New Rectangle(-8, -8, 1936, 1056)
        Assert.Equal(normal, WindowPlacement.NormalRectangle(FormWindowState.Maximized, screenRect, normal))
        Assert.Equal(normal, WindowPlacement.NormalRectangle(FormWindowState.Minimized, New Rectangle(-32000, -32000, 160, 28), normal))
    End Sub

    <Fact>
    Public Sub A_normal_window_remembers_its_own_bounds()
        Dim bounds As New Rectangle(100, 120, 900, 700)
        Assert.Equal(bounds, WindowPlacement.NormalRectangle(FormWindowState.Normal, bounds, New Rectangle(1, 2, 3, 4)))
    End Sub

    <Fact>
    Public Sub An_empty_restore_rectangle_falls_back_to_the_bounds()
        Dim bounds As New Rectangle(0, 0, 1920, 1040)
        Assert.Equal(bounds, WindowPlacement.NormalRectangle(FormWindowState.Maximized, bounds, Rectangle.Empty))
    End Sub

    <Fact>
    Public Sub A_rectangle_on_a_display_stays_where_it_was()
        Dim onSecond As New Rectangle(-1000, 50, 800, 600)
        Assert.Equal(onSecond, WindowPlacement.Place(onSecond, New List(Of Rectangle) From {Primary, LeftOfPrimary}))
    End Sub

    <Fact>
    Public Sub A_rectangle_on_a_lost_monitor_moves_to_the_nearest_surviving_one()
        ' It was on the monitor left of the primary; that monitor is unplugged.
        Dim wasOnLeft As New Rectangle(-1000, 50, 800, 600)
        Dim placed = WindowPlacement.Place(wasOnLeft, New List(Of Rectangle) From {Primary})
        Assert.True(Primary.Contains(placed), "Placed at " & placed.ToString())
        Assert.Equal(wasOnLeft.Size, placed.Size)
        Assert.Equal(wasOnLeft.Top, placed.Top)
    End Sub

    <Fact>
    Public Sub The_nearest_of_several_displays_is_chosen()
        Dim right As New Rectangle(1920, 0, 1920, 1040)
        Dim farRight As New Rectangle(5000, 300, 600, 400)
        Dim placed = WindowPlacement.Place(farRight, New List(Of Rectangle) From {Primary, right})
        Assert.True(right.Contains(placed), "Placed at " & placed.ToString())
    End Sub

    <Fact>
    Public Sub A_rectangle_larger_than_the_display_is_shrunk_to_fit()
        Dim huge As New Rectangle(-5000, -5000, 4000, 3000)
        Dim placed = WindowPlacement.Place(huge, New List(Of Rectangle) From {Primary})
        Assert.True(Primary.Contains(placed), "Placed at " & placed.ToString())
    End Sub

    <Fact>
    Public Sub A_sliver_on_screen_does_not_count_as_on_screen()
        ' Only 10 px of the window reaches the primary display: not enough to grab it.
        Dim sliver As New Rectangle(1910, 100, 800, 600)
        Dim placed = WindowPlacement.Place(sliver, New List(Of Rectangle) From {Primary})
        Assert.True(Primary.Contains(placed), "Placed at " & placed.ToString())
    End Sub

    <Fact>
    Public Sub A_window_whose_title_bar_is_off_every_display_is_moved()
        ' Audit B-16: saved straddling two stacked monitors, the upper one removed. The
        ' body overlaps the primary by 1200x500, the title bar is at y = -300.
        Dim straddling As New Rectangle(100, -300, 1200, 800)
        Dim placed = WindowPlacement.Place(straddling, New List(Of Rectangle) From {Primary})
        Assert.True(placed.Top >= Primary.Top, "Placed at " & placed.ToString())
        Assert.True(Primary.Contains(placed), "Placed at " & placed.ToString())
    End Sub

    <Fact>
    Public Sub A_window_at_the_top_edge_stays_despite_the_invisible_frame()
        Dim atTop As New Rectangle(200, Primary.Top - 7, 800, 600)
        Assert.Equal(atTop, WindowPlacement.Place(atTop, New List(Of Rectangle) From {Primary}))
    End Sub

    <Fact>
    Public Sub An_oversized_window_with_a_visible_title_bar_is_shrunk_to_the_work_area()
        ' FMSWIN-1123: 1920x1080 at 175% (work area height 996) after scaling a saved size by DPI ratio.
        Dim workArea As New Rectangle(0, 0, 1920, 996)
        Dim oversized As New Rectangle(60, 40, 2100, 1200)
        Dim placed = WindowPlacement.Place(oversized, New List(Of Rectangle) From {workArea})
        Assert.Equal(workArea, placed)
    End Sub

    <Fact>
    Public Sub A_window_taller_than_the_work_area_keeps_its_width_and_fits_vertically()
        ' First-run 800x600 scaled by 175% gives 1400x1050 on a 1920x996 work area.
        Dim workArea As New Rectangle(0, 0, 1920, 996)
        Dim tall As New Rectangle(50, 50, 1400, 1050)
        Dim placed = WindowPlacement.Place(tall, New List(Of Rectangle) From {workArea})
        Assert.Equal(New Rectangle(50, 0, 1400, 996), placed)
    End Sub

    <Fact>
    Public Sub A_window_whose_close_corner_is_off_screen_is_shifted_into_the_work_area()
        Dim workArea As New Rectangle(0, 0, 1920, 996)
        Dim clippedRight As New Rectangle(60, 40, 1890, 950)
        Dim placed = WindowPlacement.Place(clippedRight, New List(Of Rectangle) From {workArea})
        Assert.Equal(New Rectangle(30, 40, 1890, 950), placed)
        Assert.True(workArea.Contains(placed), "Placed at " & placed.ToString())
    End Sub

    <Fact>
    Public Sub A_normal_sized_window_spanning_two_aligned_monitors_stays_where_it_was()
        Dim right As New Rectangle(1920, 0, 1920, 1040)
        Dim spanning As New Rectangle(1500, 40, 800, 600)
        Assert.Equal(spanning, WindowPlacement.Place(spanning, New List(Of Rectangle) From {Primary, right}))
    End Sub

    <Fact>
    Public Sub An_oversized_window_spanning_two_monitors_is_clamped_to_the_monitor_holding_most_of_it()
        Dim right As New Rectangle(1920, 0, 1920, 900)
        Dim oversized As New Rectangle(1500, 40, 2100, 950)
        Dim placed = WindowPlacement.Place(oversized, New List(Of Rectangle) From {Primary, right})
        Assert.Equal(right, placed)
    End Sub

    <Fact>
    Public Sub No_display_information_keeps_the_rectangle()
        Dim r As New Rectangle(10, 10, 500, 400)
        Assert.Equal(r, WindowPlacement.Place(r, New List(Of Rectangle)()))
    End Sub

    <Fact>
    Public Sub Unknown_states_read_back_as_normal()
        Assert.Equal(WindowPlacement.StateNormal, WindowPlacement.ParseState(Nothing))
        Assert.Equal(WindowPlacement.StateNormal, WindowPlacement.ParseState("bogus"))
        Assert.Equal(WindowPlacement.StateMaximized, WindowPlacement.ParseState(" Maximized "))
        Assert.Equal(WindowPlacement.StateFullScreen, WindowPlacement.ParseState("fullscreen"))
    End Sub

    ' --- remembered size vs. DPI (124 UX-202) -------------------------------------------------------

    <Fact>
    Public Sub A_size_measured_at_the_same_dpi_is_applied_as_it_is()
        Assert.Equal(New Size(1100, 800), WindowPlacement.SizeForDpi(1100, 800, 120, 120))
    End Sub

    <Fact>
    Public Sub A_size_with_no_recorded_dpi_is_applied_as_it_is()
        ' Written by a build before the rule: it is device pixels at the DPI the window has now, so the first run
        ' after the update restores exactly what the user left - nothing grows, nothing shrinks.
        Assert.Equal(New Size(1100, 800), WindowPlacement.SizeForDpi(1100, 800, 0, 168))
        Assert.Equal(New Size(1100, 800), WindowPlacement.SizeForDpi(1100, 800, 168, 0))
    End Sub

    <Fact>
    Public Sub A_size_keeps_its_logical_size_across_displays()
        Dim at168 As Size = WindowPlacement.SizeForDpi(1100, 800, 120, 168)
        Assert.Equal(New Size(1540, 1120), at168)
        Assert.Equal(New Size(880, 640), WindowPlacement.SizeForDpi(at168.Width, at168.Height, 168, 96))
    End Sub

    ''' <summary>The bug the rule exists for: apply what was saved, let the window scale, save what it ended
    ''' up as, repeat. The size must not move - at any DPI, and across a monitor with another one.</summary>
    <Fact>
    Public Sub Reopening_the_window_session_after_session_never_changes_its_size()
        Dim width As Integer = 1100
        Dim height As Integer = 800
        Dim savedDpi As Integer = 120
        For Each dpi As Integer In New Integer() {120, 120, 120, 168, 168, 96, 120, 192, 120}
            Dim applied As Size = WindowPlacement.SizeForDpi(width, height, savedDpi, dpi)
            width = applied.Width
            height = applied.Height
            savedDpi = dpi
        Next
        ' Back on the 120-dpi display it started on: the same window, give or take the rounding of the trips.
        Assert.InRange(width, 1099, 1101)
        Assert.InRange(height, 799, 801)
    End Sub

    <Fact>
    Public Sub A_size_is_never_scaled_to_nothing()
        Assert.Equal(New Size(1, 1), WindowPlacement.SizeForDpi(1, 1, 960, 72))
    End Sub

    <Theory>
    <InlineData(Nothing, 0)>
    <InlineData("", 0)>
    <InlineData("abc", 0)>
    <InlineData("0", 0)>
    <InlineData("10", 0)>
    <InlineData("5000", 0)>
    <InlineData("120", 120)>
    <InlineData(" 168 ", 168)>
    Public Sub A_remembered_dpi_is_read_back_or_is_not_recorded(text As String, expected As Integer)
        Assert.Equal(expected, WindowPlacement.ParseDpi(text))
    End Sub

    ' --- a minimum that grows with the scale never passes the screen (279, T-2) -------------------------

    ''' <summary>The Settings window asks for 780 x 400 logical px times its composed scale (display x interface
    ''' scale x Windows Text size). On a 1920 px wide screen at 150 percent with Text size 200 percent that is
    ''' 2340 px: the bound brings it back to the work area, and a minimum that fits is left as it is.</summary>
    <Theory>
    <InlineData(780, 400, 1920, 1040, 780, 400)>
    <InlineData(1170, 600, 1920, 1040, 1170, 600)>
    <InlineData(2340, 1200, 1920, 1040, 1920, 1040)>
    <InlineData(1755, 900, 1366, 728, 1366, 728)>
    <InlineData(2632, 700, 1920, 1040, 1920, 700)>
    <InlineData(700, 1300, 1920, 1040, 700, 1040)>
    <InlineData(1920, 1040, 1920, 1040, 1920, 1040)>
    Public Sub A_minimum_size_never_exceeds_the_work_area_it_opens_on(wantedW As Integer, wantedH As Integer,
                                                                      areaW As Integer, areaH As Integer,
                                                                      expectedW As Integer, expectedH As Integer)
        Dim bounded As Size = WindowPlacement.BoundMinimum(New Size(wantedW, wantedH), New Rectangle(0, 0, areaW, areaH))
        Assert.Equal(New Size(expectedW, expectedH), bounded)
        ' The area may sit anywhere (a second monitor left of the primary): only its size counts.
        Assert.Equal(bounded, WindowPlacement.BoundMinimum(New Size(wantedW, wantedH), New Rectangle(-areaW, 0, areaW, areaH)))
    End Sub

    <Fact>
    Public Sub An_unknown_work_area_sets_no_bound_and_a_negative_minimum_is_none()
        Assert.Equal(New Size(2340, 1200), WindowPlacement.BoundMinimum(New Size(2340, 1200), Rectangle.Empty))
        Assert.Equal(New Size(2340, 1040), WindowPlacement.BoundMinimum(New Size(2340, 1200), New Rectangle(0, 0, 0, 1040)))
        Assert.Equal(New Size(0, 0), WindowPlacement.BoundMinimum(New Size(-5, -9), New Rectangle(0, 0, 1920, 1040)))
    End Sub

    ''' <summary>Every composed scale the Windows Text size can reach (1.0 to 2.25) on the common displays: the
    ''' bounded minimum is inside the work area, which is the whole point of the rule.</summary>
    <Fact>
    Public Sub At_every_display_and_text_size_the_settings_minimum_fits_the_work_area()
        Dim areas As Rectangle() = {New Rectangle(0, 0, 1366, 728), New Rectangle(0, 0, 1920, 1040), New Rectangle(0, 0, 2560, 1400), New Rectangle(0, 0, 3840, 2120)}
        For Each area As Rectangle In areas
            For Each display As Single In New Single() {1.0F, 1.25F, 1.5F, 2.0F}
                For Each interfaceScale As Single In New Single() {1.0F, 1.5F}
                    For Each textSize As Single In New Single() {1.0F, 1.5F, 2.0F, UiSizing.MaxTextFactor}
                        Dim composed As Single = display * interfaceScale * textSize
                        Dim wanted As New Size(CInt(Math.Round(780 * composed)), CInt(Math.Round(400 * composed)))
                        Dim bounded As Size = WindowPlacement.BoundMinimum(wanted, area)
                        Assert.True(bounded.Width <= area.Width AndAlso bounded.Height <= area.Height,
                                    String.Format("{0}x{1}: display {2} x interface {3} x text {4} still asks {5}x{6}", area.Width, area.Height, display, interfaceScale, textSize, bounded.Width, bounded.Height))
                        Assert.True(bounded.Width <= wanted.Width AndAlso bounded.Height <= wanted.Height, "the bound only ever lowers a minimum")
                    Next
                Next
            Next
        Next
    End Sub

    ' --- the order the main window applies it in -------------------------------------------------------

    Private Shared Function Source(fileName As String) As String
        Dim dir As New IO.DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If IO.File.Exists(IO.Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then
                Return IO.File.ReadAllText(IO.Path.Combine(dir.FullName, "src", fileName))
            End If
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

    <Theory>
    <InlineData("Main_Form.Lifecycle.vb", "AppDpi")>
    Public Sub The_dpi_a_size_was_measured_at_is_written_with_it_and_read_back(fileName As String, key As String)
        Dim text As String = Source(fileName)
        Assert.Contains("""" & key & """", text)
        Assert.Contains("WindowPlacement.ParseDpi(", text)
        Assert.Contains("WindowPlacement.SizeForDpi(", text)
    End Sub

End Class
#End If
