#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports Xunit

''' <summary>
''' The pure half of the floating chrome (002 section 10, cases 1, 2, 8, 9): the scale, the row layout, the
''' theme arithmetic and the metrics. Whole-file "#If Not NETFRAMEWORK" like the code under test - the
''' x86 viewer has no floating chrome.
''' </summary>
Public Class ChromeFoundationTests

    ' --- UiScale (case 1) -----------------------------------------------------------------

    <Fact>
    Public Sub Px_is_monotonic_never_zero_for_a_positive_size_and_deterministic()
        For Each factor As Single In New Single() {0.9F, 1.0F, 1.25F, 1.5F, 1.75F, 2.0F}
            Dim previous As Integer = 0
            For logical As Integer = 1 To 200
                Dim px As Integer = UiScale.Px(logical, factor)
                Assert.True(px >= 1, "Px(" & logical & ", " & factor & ") must not be zero.")
                Assert.True(px >= previous, "Px must never decrease as the logical size grows.")
                Assert.Equal(px, UiScale.Px(logical, factor))
                previous = px
            Next
        Next
    End Sub

    <Fact>
    Public Sub Panel_size_presets_multiply_the_scale_and_medium_is_the_historical_size()
        Assert.Equal(1.0F, UiScale.SizeMultiplier("medium", 1000.0F))
        Assert.Equal(1.0F, UiScale.SizeMultiplier("", 1000.0F))
        Assert.Equal(1.0F, UiScale.SizeMultiplier(Nothing, 1000.0F))
        Assert.Equal(1.0F, UiScale.SizeMultiplier("nonsense", 1000.0F))
        Assert.Equal(UiScale.SmallPreset, UiScale.SizeMultiplier("small", 3000.0F))
        Assert.Equal(UiScale.LargePreset, UiScale.SizeMultiplier("large", 300.0F))
        Assert.True(UiScale.SmallPreset < 1.0F AndAlso 1.0F < UiScale.LargePreset)
    End Sub

    <Fact>
    Public Sub Adaptive_size_is_bounded_stepped_and_never_shrinks_as_the_window_grows()
        Assert.Equal(1.0F, UiScale.AdaptiveMultiplier(UiScale.AdaptiveReferenceWidth))
        Assert.Equal(1.0F, UiScale.AdaptiveMultiplier(0.0F))
        Assert.Equal(1.0F, UiScale.AdaptiveMultiplier(Single.NaN))
        Dim previous As Single = 0.0F
        For width As Integer = 100 To 6000 Step 7
            Dim value As Single = UiScale.AdaptiveMultiplier(width)
            Assert.InRange(value, UiScale.AdaptiveMin, UiScale.AdaptiveMax)
            Assert.True(value >= previous, "The adaptive size must not shrink as the window widens.")
            previous = value
        Next
        Assert.Equal(UiScale.AdaptiveMin, UiScale.AdaptiveMultiplier(100.0F))
        Assert.Equal(UiScale.AdaptiveMax, UiScale.AdaptiveMultiplier(6000.0F))
        ' Step-quantised: a one-pixel drag of the window edge does not change it.
        Assert.Equal(UiScale.AdaptiveMultiplier(1600.0F), UiScale.AdaptiveMultiplier(1601.0F))
    End Sub

    <Fact>
    Public Sub Px_of_a_non_size_is_zero_and_a_bad_factor_falls_back_to_one()
        Assert.Equal(0, UiScale.Px(0, 1.5F))
        Assert.Equal(0, UiScale.Px(-3, 1.5F))
        Assert.Equal(10, UiScale.Px(10, 0.0F))
        Assert.Equal(10, UiScale.Px(10, Single.NaN))
        Assert.Equal(10, UiScale.Px(10, -2.0F))
    End Sub

    <Theory>
    <InlineData(0, 0)>
    <InlineData(-5, 0)>
    <InlineData(1, 90)>
    <InlineData(89, 90)>
    <InlineData(90, 90)>
    <InlineData(120, 120)>
    <InlineData(150, 150)>
    <InlineData(151, 150)>
    <InlineData(Integer.MaxValue, 150)>
    Public Sub The_percent_clamps_exactly_as_the_preference_promises(raw As Integer, expected As Integer)
        Assert.Equal(expected, UiScale.NormalizePercent(raw))
    End Sub

    <Fact>
    Public Sub Automatic_follows_the_process_dpi_and_an_explicit_percent_ignores_it()
        Assert.Equal(1.0F, UiScale.Factor(0, 96))
        Assert.Equal(1.75F, UiScale.Factor(0, 168), 3)
        Assert.Equal(1.25F, UiScale.Factor(0, 120), 3)
        ' An explicit choice is the user's, whatever the monitor says.
        Assert.Equal(1.2F, UiScale.Factor(120, 192), 3)
        Assert.Equal(1.5F, UiScale.Factor(999, 96), 3)
        Assert.Equal(0.9F, UiScale.Factor(40, 96), 3)
    End Sub

    <Fact>
    Public Sub Automatic_survives_a_nonsense_dpi()
        Assert.Equal(1.0F, UiScale.Factor(0, 0))
        Assert.Equal(1.0F, UiScale.Factor(0, -96))
        Assert.Equal(1.0F, UiScale.Factor(0, 48))
        Assert.Equal(4.0F, UiScale.Factor(0, 9600))
    End Sub

    ' --- metrics (case 8) -------------------------------------------------------------------

    <Fact>
    Public Sub No_item_is_smaller_than_the_pointer_minimum_at_any_scale()
        Assert.Equal(24, ChromeMetrics.ItemHeight)
        Assert.Equal(24, ChromeMetrics.MinTarget)
        Assert.Equal(2, ChromeMetrics.ItemCorner)
        Assert.Equal(1, ChromeMetrics.FocusRingWidth)
        Assert.Equal(3, ChromeMetrics.FocusRingInset)
        Assert.Equal(2, ChromeMetrics.DefaultRingWidth)
        For Each percent As Integer In New Integer() {0, 90, 100, 125, 150}
            Dim factor As Single = UiScale.Factor(percent, 96)
            Assert.True(UiScale.Px(ChromeMetrics.ItemHeight, factor) >= UiScale.Px(ChromeMetrics.MinTarget, factor))
            ' The floor is the surface's: a scale under 100 % shrinks the look, never the hit target.
            Using surface As New ChromeSurface()
                surface.Configure(Nothing, factor, False, Nothing, Nothing)
                Assert.True(surface.ItemHeight() >= 24, "The item height must clear the compact pointer floor of 24 px at " & percent & " %.")
            End Using
        Next
        Assert.True(ChromeMetrics.ItemHeight >= ChromeMetrics.MinTarget)
        Assert.True(ChromeMetrics.RowHeight >= ChromeMetrics.ItemHeight)
    End Sub

    ' --- ChromeLayout (case 2) -------------------------------------------------------------------

    Private Shared Function Slots(ParamArray widths As Integer()) As List(Of ChromeSlot)
        Dim result As New List(Of ChromeSlot)()
        For i As Integer = 0 To widths.Length - 1
            result.Add(New ChromeSlot("item" & i, widths(i)))
        Next
        Return result
    End Function

    Private Shared Sub AssertNoOverlap(layout As ChromeRowLayout, Optional ignoreEmpty As Boolean = True)
        Dim shown As New List(Of Rectangle)()
        For i As Integer = 0 To layout.Rects.Length - 1
            If Not layout.Overflowed(i) Then shown.Add(layout.Rects(i))
        Next
        If layout.HasOverflow Then shown.Add(layout.OverflowButton)
        For a As Integer = 0 To shown.Count - 1
            For b As Integer = a + 1 To shown.Count - 1
                Assert.False(shown(a).IntersectsWith(shown(b)), "Rectangles " & a & " and " & b & " overlap.")
            Next
        Next
    End Sub

    <Fact>
    Public Sub When_everything_fits_nothing_overflows_and_nothing_is_narrowed()
        Dim items As List(Of ChromeSlot) = Slots(28, 28, 28, 28, 28)
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 400, 28, 4, 28)
        Assert.False(layout.HasOverflow)
        Assert.Empty(layout.OverflowIndexes())
        For i As Integer = 0 To 4
            Assert.Equal(28, layout.Rects(i).Width)
            Assert.Equal(i * 32, layout.Rects(i).X)
            Assert.Equal(28, layout.Rects(i).Height)
        Next
        AssertNoOverlap(layout)
    End Sub

    <Fact>
    Public Sub Narrowing_moves_the_last_items_into_the_menu_in_reading_order()
        Dim items As List(Of ChromeSlot) = Slots(28, 28, 28, 28, 28)
        ' Room for three items and the "more" button: 3*28 + 2*4 + 4 + 28 = 124.
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 124, 28, 4, 28)
        Assert.True(layout.HasOverflow)
        Assert.Equal(New List(Of Integer) From {3, 4}, layout.OverflowIndexes())
        Assert.Equal(Rectangle.Empty, layout.Rects(3))
        Assert.Equal(Rectangle.Empty, layout.Rects(4))
        Assert.True(layout.OverflowButton.Right <= 124)
        AssertNoOverlap(layout)

        ' One pixel narrower costs one more item - never a different one.
        Dim narrower As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 123, 28, 4, 28)
        Assert.Equal(New List(Of Integer) From {2, 3, 4}, narrower.OverflowIndexes())
    End Sub

    <Fact>
    Public Sub The_flexible_item_shrinks_before_any_item_is_dropped()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("a", 28), New ChromeSlot("path", 320, 90), New ChromeSlot("b", 28), New ChromeSlot("c", 28)}
        ' Natural: 28+320+28+28 + 3*4 = 416. At 300 the path gives up 116 px and nothing overflows.
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 300, 28, 4, 28)
        Assert.False(layout.HasOverflow)
        Assert.Equal(204, layout.Rects(1).Width)
        Assert.Equal(300, layout.Rects(3).Right)
        AssertNoOverlap(layout)
    End Sub

    <Fact>
    Public Sub At_its_minimum_the_flexible_item_holds_and_the_tail_collapses_then_it_takes_back_the_spare()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("a", 28, pinned:=True), New ChromeSlot("path", 320, 90, pinned:=True),
            New ChromeSlot("b", 28), New ChromeSlot("c", 28)}
        ' 28 + 90 + 28 + 28 + 12 = 186 is the floor; below it the tail starts to go.
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 160, 28, 4, 28)
        Assert.True(layout.HasOverflow)
        Assert.Equal(New List(Of Integer) From {2, 3}, layout.OverflowIndexes())
        ' "a" + path + more = 28 + 4 + path + 4 + 28 = 160 -> the path takes everything that is left.
        Assert.Equal(96, layout.Rects(1).Width)
        Assert.True(layout.Rects(1).Width <= 320)
        AssertNoOverlap(layout)
    End Sub

    <Fact>
    Public Sub A_pinned_item_never_collapses_even_when_it_is_last()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("core", 28, pinned:=True), New ChromeSlot("x", 28), New ChromeSlot("y", 28), New ChromeSlot("pin2", 28, pinned:=True)}
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 80, 28, 4, 28)
        Assert.False(layout.Overflowed(0))
        Assert.False(layout.Overflowed(3))
        Assert.True(layout.Overflowed(1))
        Assert.True(layout.Overflowed(2))
    End Sub

    <Fact>
    Public Sub Only_a_pinned_core_left_is_kept_rather_than_looping()
        Dim items As New List(Of ChromeSlot) From {New ChromeSlot("core", 100, pinned:=True)}
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 10, 28, 4, 28)
        Assert.False(layout.HasOverflow)
        Assert.False(layout.Overflowed(0))
    End Sub

    <Fact>
    Public Sub A_right_to_left_row_is_the_same_row_mirrored_with_nothing_overlapping()
        Dim items As List(Of ChromeSlot) = Slots(28, 40, 28, 28, 28)
        For Each width As Integer In New Integer() {300, 180, 124, 90}
            Dim ltr As ChromeRowLayout = ChromeLayout.ArrangeRow(items, width, 28, 4, 28, rightToLeft:=False)
            Dim rtl As ChromeRowLayout = ChromeLayout.ArrangeRow(items, width, 28, 4, 28, rightToLeft:=True)
            Assert.Equal(ltr.OverflowIndexes(), rtl.OverflowIndexes())
            For i As Integer = 0 To items.Count - 1
                If ltr.Overflowed(i) Then Continue For
                Assert.Equal(width - ltr.Rects(i).Right, rtl.Rects(i).X)
                Assert.Equal(ltr.Rects(i).Width, rtl.Rects(i).Width)
                Assert.True(rtl.Rects(i).X >= 0 AndAlso rtl.Rects(i).Right <= width)
            Next
            AssertNoOverlap(rtl)
        Next
        ' The first item of the reading order is on the RIGHT in a right-to-left row.
        Dim wide As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 300, 28, 4, 28, rightToLeft:=True)
        Assert.True(wide.Rects(0).X > wide.Rects(1).X)
    End Sub

    <Fact>
    Public Sub An_empty_row_and_a_zero_width_are_harmless()
        Dim empty As ChromeRowLayout = ChromeLayout.ArrangeRow(New List(Of ChromeSlot)(), 100, 28, 4, 28)
        Assert.Empty(empty.Rects)
        Assert.False(empty.HasOverflow)
        Dim none As ChromeRowLayout = ChromeLayout.ArrangeRow(Slots(28, 28), 0, 28, 4, 28)
        Assert.True(none.HasOverflow)
    End Sub

    ' --- kept places: a conditional item that is away still holds its slot (125 UX-313b) ---------

    <Fact>
    Public Sub A_kept_place_holds_the_items_after_it_where_they_are_while_the_row_has_room()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("a", 28), New ChromeSlot("away", 40, soft:=True), New ChromeSlot("b", 28)}
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 400, 28, 4, 28)
        Assert.False(layout.HasOverflow)
        ' a at 0, the kept place at 32 (40 wide), b right after it at 76.
        Assert.Equal(32, layout.Rects(1).X)
        Assert.Equal(76, layout.Rects(2).X)
        ' Without the place b would stand at 32: the place is what keeps b still when the item comes back.
        Dim without As ChromeRowLayout = ChromeLayout.ArrangeRow(Slots(28, 28), 400, 28, 4, 28)
        Assert.Equal(32, without.Rects(1).X)
    End Sub

    <Fact>
    Public Sub Kept_places_go_first_the_last_one_first_before_the_path_shrinks_or_anything_overflows()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("a", 28), New ChromeSlot("path", 320, 90), New ChromeSlot("away1", 40, soft:=True),
            New ChromeSlot("b", 28), New ChromeSlot("away2", 40, soft:=True), New ChromeSlot("c", 28)}
        ' Natural 28+320+40+28+40+28 + 5*4 = 504. At 460 the LAST place goes (460 - 40 - 4 = fits) and the first stays.
        Dim layout As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 460, 28, 4, 28)
        Assert.False(layout.HasOverflow)
        Assert.Equal(320, layout.Rects(1).Width)
        Assert.Equal(40, layout.Rects(2).Width)
        Assert.Equal(Rectangle.Empty, layout.Rects(4))
        Assert.False(layout.Overflowed(4))
        ' At 416 both are gone and the path is still at its full width - nothing was narrowed or sent to the menu.
        Dim tighter As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 416, 28, 4, 28)
        Assert.False(tighter.HasOverflow)
        Assert.Equal(320, tighter.Rects(1).Width)
        Assert.Equal(Rectangle.Empty, tighter.Rects(2))
        Assert.Equal(Rectangle.Empty, tighter.Rects(4))
        Assert.Equal(416, tighter.Rects(5).Right)
        ' Only below that does the path give width up, exactly as it did before places existed.
        Dim narrow As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 300, 28, 4, 28)
        Assert.False(narrow.HasOverflow)
        Assert.Equal(204, narrow.Rects(1).Width)
        AssertNoOverlap(narrow)
    End Sub

    <Fact>
    Public Sub A_kept_place_is_never_what_goes_into_the_more_menu_and_the_real_tail_still_does()
        Dim items As New List(Of ChromeSlot) From {
            New ChromeSlot("core", 28, pinned:=True), New ChromeSlot("away", 60, soft:=True),
            New ChromeSlot("x", 28), New ChromeSlot("y", 28)}
        ' Room for core + x + y only: 28+4+28+4+28 = 92. The place is dropped, nothing overflows.
        Dim fits As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 92, 28, 4, 20)
        Assert.False(fits.HasOverflow)
        Assert.False(fits.Overflowed(1))
        ' Narrower than that the REAL last item collapses (core + x + the 20 px button = 84), in reading order,
        ' and the place stays out of the list.
        Dim narrower As ChromeRowLayout = ChromeLayout.ArrangeRow(items, 90, 28, 4, 20)
        Assert.True(narrower.HasOverflow)
        Assert.Equal(New List(Of Integer) From {3}, narrower.OverflowIndexes())
        AssertNoOverlap(narrower)
    End Sub

    <Fact>
    Public Sub A_kept_place_is_not_a_droppable_item_for_the_pinned_core_floor()
        Dim onlyPlaces As New List(Of ChromeSlot) From {
            New ChromeSlot("core", 28, pinned:=True), New ChromeSlot("away", 60, soft:=True)}
        ' No real item can collapse, so no "more" button is reserved for it.
        Assert.Equal(28, ChromeLayout.PinnedCoreWidth(onlyPlaces, 4, 28))
        Dim withTail As New List(Of ChromeSlot) From {
            New ChromeSlot("core", 28, pinned:=True), New ChromeSlot("x", 28)}
        Assert.Equal(28 + 4 + 28, ChromeLayout.PinnedCoreWidth(withTail, 4, 28))
    End Sub

    <Fact>
    Public Sub Natural_width_counts_the_gaps_between_items_only()
        Assert.Equal(0, ChromeLayout.NaturalWidth(New List(Of ChromeSlot)(), 4))
        Assert.Equal(28, ChromeLayout.NaturalWidth(Slots(28), 4))
        Assert.Equal(28 * 5 + 4 * 4, ChromeLayout.NaturalWidth(Slots(28, 28, 28, 28, 28), 4))
    End Sub

    ' --- ChromeTheme (cases 7 and 9) --------------------------------------------------------------

    <Fact>
    Public Sub Blend_is_exact_at_the_ends_clamped_beyond_them_and_always_opaque()
        Dim a As Color = Color.FromArgb(10, 20, 30)
        Dim b As Color = Color.FromArgb(210, 220, 230)
        Assert.Equal(Color.FromArgb(255, 10, 20, 30), ChromeTheme.Blend(a, b, 0.0F))
        Assert.Equal(Color.FromArgb(255, 210, 220, 230), ChromeTheme.Blend(a, b, 1.0F))
        Assert.Equal(ChromeTheme.Blend(a, b, 1.0F), ChromeTheme.Blend(a, b, 5.0F))
        Assert.Equal(ChromeTheme.Blend(a, b, 0.0F), ChromeTheme.Blend(a, b, -1.0F))
        Assert.Equal(ChromeTheme.Blend(a, b, 0.0F), ChromeTheme.Blend(a, b, Single.NaN))
        Assert.Equal(Color.FromArgb(255, 110, 120, 130), ChromeTheme.Blend(a, b, 0.5F))
    End Sub

    ''' <summary>The floating panels' theme as Main_Form builds it (L0303 S-2): the panel colour model's.</summary>
    Private Shared Function PanelTheme(sample As Color, scheme As Integer, Optional opacityPercent As Integer = 86) As ChromeTheme
        Return ChromeTheme.FromColours(PanelColourModel.ForSample(sample, scheme, Nothing, opacityPercent,
                                                                  Color.FromArgb(0, 120, 215), False))
    End Function

    <Fact>
    Public Sub The_theme_follows_the_scheme_and_the_states_are_ordered_by_strength()
        Dim dark As ChromeTheme = PanelTheme(Color.Black, 1)
        ' The black scheme's panel is the dark palette's surface (R-3), not the picture's pure black.
        Assert.Equal(Color.FromArgb(255, 32, 32, 32).ToArgb(), dark.PanelFill.ToArgb())
        Assert.Equal(0.86R, dark.PanelOpacity, 3)
        Assert.True(dark.AllowsAnimation)
        Assert.False(dark.IsHighContrast)
        ' R-5: on dark, hover lifts the fill and pressed lifts it further; the ink reads on all three.
        Assert.True(ChromeTheme.RelativeLuminance(dark.PanelFill) < ChromeTheme.RelativeLuminance(dark.ItemHover))
        Assert.True(ChromeTheme.RelativeLuminance(dark.ItemHover) < ChromeTheme.RelativeLuminance(dark.ItemPressed))
        Assert.True(ChromeTheme.ContrastRatio(dark.ItemHover, dark.PanelFill) >= 1.15R)
        For Each f As Color In {dark.PanelFill, dark.ItemHover, dark.ItemPressed}
            Assert.True(ChromeTheme.ContrastRatio(dark.Foreground, f) >= 4.5R)
        Next
        ' R-6: the disabled ink sits between the fill and the ink and still reads at 3:1.
        Assert.True(ChromeTheme.RelativeLuminance(dark.DisabledForeground) < ChromeTheme.RelativeLuminance(dark.Foreground))
        Assert.True(ChromeTheme.ContrastRatio(dark.DisabledForeground, dark.PanelFill) >= 3.0R)

        Dim light As ChromeTheme = PanelTheme(Color.White, 2)
        Assert.True(ChromeTheme.RelativeLuminance(light.PanelFill) > ChromeTheme.RelativeLuminance(light.ItemHover))
        Assert.True(ChromeTheme.RelativeLuminance(light.ItemHover) > ChromeTheme.RelativeLuminance(light.ItemPressed))
    End Sub

    <Fact>
    Public Sub Only_the_destructive_item_wears_the_danger_ink_on_neutral_face()
        Dim t As ChromeTheme = PanelTheme(Color.Black, 1)
        ' STYLE_FINAL 8.7 / AM-14 / FMSWIN-0530: destructive items wear Danger ink on the neutral face, never a red fill.
        Assert.True(t.FillFor(True, False, True, False, False).IsEmpty)
        Assert.Equal(t.ItemHover, t.FillFor(True, False, True, True, False))
        Assert.Equal(t.ItemPressed, t.FillFor(True, False, True, True, True))
        Dim ink As Color = t.InkFor(True, False, True, False)
        Assert.Equal(t.DestructiveForeground, ink)
        Assert.True(ink.R > ink.G AndAlso ink.R > ink.B)
        For Each f As Color In {t.PanelFill, t.ItemHover, t.ItemPressed}
            Assert.True(ChromeTheme.ContrastRatio(ink, f) >= 4.5R)
        Next
        ' An ordinary item rests transparent and uses the neutral foreground ink.
        Assert.True(t.FillFor(True, False, False, False, False).IsEmpty)
        Assert.Equal(t.Foreground, t.InkFor(True, False, False, False))
    End Sub

    <Fact>
    Public Sub A_checked_toggle_uses_the_neutral_held_face_and_a_disabled_item_no_response_at_all()
        Dim t As ChromeTheme = PanelTheme(Color.Black, 1)
        ' STYLE_FINAL 8.7 (.tb.on): held toggle uses the neutral control face + foreground ink + AccentRing bar, never solid accent fill.
        Assert.Equal(t.ItemHover, t.FillFor(True, True, False, False, False))
        Assert.Equal(t.ItemHover, t.FillFor(True, True, False, True, False))
        Assert.Equal(t.ItemPressed, t.FillFor(True, True, False, True, True))
        Assert.Equal(t.Foreground, t.InkFor(True, True, False, False))
        Assert.True(ChromeTheme.ContrastRatio(t.Foreground, t.ItemHover) >= 4.5R)
        Assert.True(ChromeTheme.ContrastRatio(t.FocusRing, t.ItemHover) >= 3.0R)
        Assert.True(t.FillFor(False, False, False, True, True).IsEmpty)
        Assert.Equal(t.DisabledForeground, t.InkFor(False, True, True, True))
        ' The pins and the status roles are the model's solved inks.
        Assert.True(ChromeTheme.ContrastRatio(t.PinRestInk(True), t.PanelFill) >= 4.5R)
        Assert.True(ChromeTheme.ContrastRatio(t.PinRestInk(False), t.PanelFill) >= 3.0R)
        Assert.False(t.ToneInk(NotifyLevel.Warning).IsEmpty)
        Assert.False(t.ToneInk(NotifyLevel.Error).IsEmpty)
        Assert.True(t.ToneInk(NotifyLevel.Info).IsEmpty)
    End Sub

    <Fact>
    Public Sub High_contrast_drops_translucency_animation_and_the_accent_fill()
        Dim t As ChromeTheme = ChromeTheme.FromScheme(Color.Black, Color.White, True)
        Assert.True(t.IsHighContrast)
        Assert.Equal(1.0R, t.PanelOpacity)
        Assert.False(t.AllowsAnimation)
        Assert.Equal(SystemColors.Window, t.PanelFill)
        Assert.Equal(SystemColors.WindowText, t.Foreground)
        ' A checked item is not told apart by an accent fill that may not read: the system's pair does it.
        Assert.True(t.FillFor(True, True, False, False, False).IsEmpty)
        Assert.Equal(SystemColors.Highlight, t.FillFor(True, False, False, True, False))
        Assert.Equal(SystemColors.HighlightText, t.InkFor(True, False, False, True))
        Assert.Equal(SystemColors.HighlightText, t.InkFor(True, False, True, True))
    End Sub

    <Fact>
    Public Sub Contrasting_text_is_black_on_light_and_white_on_dark()
        Assert.Equal(Color.White, ChromeTheme.ContrastingText(Color.Black))
        Assert.Equal(Color.Black, ChromeTheme.ContrastingText(Color.White))
        Assert.True(ChromeTheme.IsDark(Color.FromArgb(20, 30, 40)))
        Assert.False(ChromeTheme.IsDark(Color.FromArgb(200, 210, 220)))
    End Sub

    <Fact>
    Public Sub Mid_tone_olive_and_khaki_colors_take_the_wcag_better_ink()
        Dim olive As Color = Color.FromArgb(80, 91, 69)
        Dim khaki As Color = Color.FromArgb(148, 132, 119)
        Assert.True(ChromeTheme.IsDark(olive))
        Assert.Equal(Color.White, ChromeTheme.ContrastingText(olive))
        ' L0303 R-1: khaki is no longer "dark" by a luma-140 rule - black reads at 5.8:1 where white
        ' read at 3.60:1.
        Assert.False(ChromeTheme.IsDark(khaki))
        Assert.Equal(Color.Black, ChromeTheme.ContrastingText(khaki))
        Assert.True(ChromeTheme.ContrastRatio(ChromeTheme.ContrastingText(khaki), khaki) >= 4.5R)
        ' The panels (L0303 R-1, R-4): olive and khaki give a dark-tone panel whose ink is the dark palette's
        ' text and reads at 4.5:1 - no longer white on khaki at 3.60:1.
        For Each sample As Color In {olive, khaki}
            Dim panel As ChromeTheme = PanelTheme(sample, 0)
            Assert.Equal(Color.FromArgb(255, 240, 240, 240).ToArgb(), panel.Foreground.ToArgb())
            Assert.True(ChromeTheme.ContrastRatio(panel.Foreground, panel.PanelFill) >= 4.5R)
        Next
    End Sub

    <Fact>
    Public Sub Menu_theme_is_opaque_and_uses_palette_surfaces()
        Assert.Equal(24, ChromeMetrics.MenuRowHeight)
        Assert.Equal(176, ChromeMetrics.MenuMinWidth)
        Assert.Equal(0, ChromeMetrics.MenuPanelCorner)
        Assert.Equal(0, ChromeMetrics.MenuItemCorner)
        For Each palette As ThemePalette In {ThemePalette.Dark, ThemePalette.Light}
            Dim menu As ChromeTheme = ChromeTheme.ForMenu(palette)
            Assert.True(menu.IsMenu)
            Assert.Equal(ChromeMetrics.MenuPanelCorner, menu.PanelCornerRadius)
            Assert.Equal(1.0R, menu.PanelOpacity)
            Assert.False(menu.AllowsAnimation)
            Assert.Equal(palette.SurfaceRaised, menu.PanelFill)
            Assert.Equal(palette.TextPrimary, menu.Foreground)
            ' Solid selection fill and selection ink on the current row (STYLE_FINAL 6.4).
            Assert.True(ChromeTheme.ContrastRatio(menu.ItemHover, menu.PanelFill) >= 3.0R)
            Assert.True(ChromeTheme.ContrastRatio(menu.SelectionInk, menu.ItemHover) >= 4.5R)
            Assert.Equal(menu.ItemHover, menu.FillFor(True, False, False, True, False))
            Assert.Equal(menu.ItemPressed, menu.FillFor(True, False, False, True, True))
            Assert.Equal(menu.SelectionInk, menu.InkFor(True, False, False, True))
            ' Checked row rests on neutral face with foreground ink; hovered uses selection fill/ink.
            Assert.True(menu.FillFor(True, True, False, False, False).IsEmpty)
            Assert.Equal(menu.Foreground, menu.InkFor(True, True, False, False))
            Assert.Equal(menu.ItemHover, menu.FillFor(True, True, False, True, False))
            Assert.Equal(menu.SelectionInk, menu.InkFor(True, True, False, True))
            ' Destructive menu item: neutral face, Danger role ink at rest; SelectionFill/SelectionInk on hover.
            Assert.True(menu.FillFor(True, False, True, False, False).IsEmpty)
            Assert.Equal(menu.ItemHover, menu.FillFor(True, False, True, True, False))
            Assert.Equal(menu.ItemPressed, menu.FillFor(True, False, True, True, True))
            Dim dangerInk As Color = menu.InkFor(True, False, True, False)
            Assert.Equal(menu.DestructiveForeground, dangerInk)
            Assert.True(dangerInk.R > dangerInk.G AndAlso dangerInk.R > dangerInk.B)
            Assert.True(ChromeTheme.ContrastRatio(dangerInk, menu.PanelFill) >= 4.5R)
            Assert.Equal(menu.SelectionInk, menu.InkFor(True, False, True, True))
        Next
    End Sub

End Class
#End If
