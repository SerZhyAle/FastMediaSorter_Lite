#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports Xunit

''' <summary>
''' The pure auto-hide cycle of the floating chrome (117). The leave-to-hide decision, the fade
''' step and the pin algebra the panels share with the recipients overlay - all as functions of
''' an injected clock, with no window and no timer.
''' </summary>
Public Class ChromeAutoHideTests

    ' --- the leave-to-hide countdown (117 Ф-1) -------------------------------------

    Private Structure TickState
        Public Wanted As Boolean
        Public LastActivity As Long
    End Structure

    ''' <summary>One tick through the policy. Argument order: nowMs, pinned, over, hold, hotZone, active.</summary>
    Private Shared Function Step_(ByRef state As TickState, nowMs As Long, pinned As Boolean,
                                  over As Boolean, hold As Boolean, hotZone As Boolean,
                                  active As Boolean) As Boolean
        Return ChromeAutoHide.NextWanted(nowMs, state.Wanted, state.LastActivity,
                                         pinned, over, hold, hotZone, active)
    End Function

    <Fact>
    Public Sub Countdown_starts_at_the_leave_and_hides_after_exactly_five_seconds()
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        ' Held up by the pointer: the activity keeps refreshing, so the countdown is zero on leave.
        Assert.True(Step_(state, 1000, False, True, False, False, True))
        Assert.Equal(1000L, state.LastActivity)
        Assert.True(Step_(state, 2500, False, True, False, False, True))
        Assert.Equal(2500L, state.LastActivity)
        ' Left at 2500: one millisecond before the boundary it is still up.
        Assert.True(Step_(state, 2500 + ChromeMetrics.PanelHideDelayMilliseconds - 1, False, False, False, False, True))
        ' At the boundary it lets go.
        Assert.False(Step_(state, 2500 + ChromeMetrics.PanelHideDelayMilliseconds, False, False, False, False, True))
    End Sub

    ' --- the status panel held up by a file operation (RevealStatusOnFileOperation) ---

    <Fact>
    Public Sub File_operation_reveal_does_nothing_while_the_setting_is_off()
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(False, 1000, 900, 0))
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(False, 1000, 900, 3))
    End Sub

    <Fact>
    Public Sub File_operation_reveal_ends_exactly_three_seconds_after_the_last_operation()
        Assert.Equal(3000, ChromeMetrics.FileOperationRevealMilliseconds)
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 5000 + 2999, 5000, 0))
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(True, 5000 + 3000, 5000, 0))
    End Sub

    <Fact>
    Public Sub A_quick_run_of_operations_ends_three_seconds_after_the_final_one()
        ' Presses at 0, 400 and 900 ms: each restarts the count, none starts a second showing.
        Dim last As Long = 0
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 100, last, 0))
        last = 400
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 3300, last, 0), "the first press's 3 s are over, the second's are not")
        last = 900
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 900 + 2999, last, 0))
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(True, 900 + 3000, last, 0))
    End Sub

    <Fact>
    Public Sub An_operation_still_running_holds_the_panel_whatever_the_clock_says()
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 60000, 1000, 1))
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 60000, -1L, 2))
        ' The count starts again when it finishes (the caller stamps the finish).
        Assert.True(ChromeAutoHide.FileOperationRevealHeld(True, 60000 + 2999, 60000, 0))
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(True, 60000 + 3000, 60000, 0))
    End Sub

    <Fact>
    Public Sub File_operation_reveal_needs_an_operation_to_have_happened()
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(True, 0, -1L, 0))
        Assert.False(ChromeAutoHide.FileOperationRevealHeld(True, 123456, -1L, 0))
    End Sub

    <Fact>
    Public Sub Re_entry_cancels_the_countdown_and_restarts_it_on_the_next_leave()
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        Assert.True(Step_(state, 1000, False, True, False, False, True))
        ' Left at 1000, gone for 3 s, back over the panel while it is still fading.
        Assert.True(Step_(state, 4000, False, True, False, False, True))
        Assert.Equal(4000L, state.LastActivity)
        ' Left again at 4000: a fresh 5 s, not the remainder of the first one.
        Assert.True(Step_(state, 4000 + ChromeMetrics.PanelHideDelayMilliseconds - 1, False, False, False, False, True))
        Assert.False(Step_(state, 4000 + ChromeMetrics.PanelHideDelayMilliseconds, False, False, False, False, True))
    End Sub

    <Fact>
    Public Sub The_countdown_is_the_fixed_five_second_constant_not_the_video_setting()
        ' 117 Ф-1: the panels stopped borrowing VideoControlsHideDelaySec (default 3 s). The
        ' boundary must sit at the chrome's own constant - visibly not at the video default.
        Assert.Equal(5000, ChromeMetrics.PanelHideDelayMilliseconds)
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        Assert.True(Step_(state, 3000, False, False, False, False, True), "3 s (the video default) must not hide a panel")
        Assert.False(Step_(state, 5000, False, False, False, False, True))
    End Sub

    <Fact>
    Public Sub Losing_window_activation_hides_an_unpinned_panel_immediately()
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        Assert.True(Step_(state, 1000, False, True, False, False, True))
        ' One millisecond after the leave the window deactivates: no countdown grace.
        Assert.False(Step_(state, 1001, False, False, False, False, False))
    End Sub

    <Fact>
    Public Sub Hidden_unpinned_surface_is_never_revealed_while_window_is_inactive()
        Dim state As New TickState With {.Wanted = False, .LastActivity = 500}
        Assert.False(Step_(state, 1000, pinned:=False, over:=True, hold:=False, hotZone:=False, active:=False))
        Assert.False(Step_(state, 1100, pinned:=False, over:=False, hold:=False, hotZone:=True, active:=False))
        Assert.False(Step_(state, 1200, pinned:=False, over:=True, hold:=True, hotZone:=True, active:=False))
        Assert.Equal(500L, state.LastActivity)
    End Sub

    <Fact>
    Public Sub Visible_unpinned_surface_survives_inactivity_only_while_pointer_is_over_it()
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        Assert.True(Step_(state, 1000, pinned:=False, over:=True, hold:=False, hotZone:=False, active:=False))
        Assert.Equal(1000L, state.LastActivity)
        Assert.False(Step_(state, 1001, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=False))
    End Sub

    <Fact>
    Public Sub Pointer_targets_viewer_surface_accepts_only_viewer_and_chrome_roots()
        Dim viewer As New IntPtr(100)
        Dim rowHost As New IntPtr(101)
        Dim overlayHost As New IntPtr(102)
        Dim transportHost As New IntPtr(103)
        Dim settingsWindow As New IntPtr(200)
        Dim foreignApp As New IntPtr(300)
        Dim roots As IntPtr() = {viewer, rowHost, overlayHost, transportHost, IntPtr.Zero}

        Assert.True(ChromeAutoHide.PointerTargetsViewerSurface(viewer, roots))
        Assert.True(ChromeAutoHide.PointerTargetsViewerSurface(rowHost, roots))
        Assert.True(ChromeAutoHide.PointerTargetsViewerSurface(overlayHost, roots))
        Assert.True(ChromeAutoHide.PointerTargetsViewerSurface(transportHost, roots))
        Assert.False(ChromeAutoHide.PointerTargetsViewerSurface(settingsWindow, roots))
        Assert.False(ChromeAutoHide.PointerTargetsViewerSurface(foreignApp, roots))
        Assert.False(ChromeAutoHide.PointerTargetsViewerSurface(IntPtr.Zero, roots))
        Assert.False(ChromeAutoHide.PointerTargetsViewerSurface(viewer, Nothing))
    End Sub

    <Fact>
    Public Sub Holds_keep_the_panel_up_only_while_the_window_is_active()
        Dim state As New TickState With {.Wanted = True, .LastActivity = 0}
        ' A popup / path editing / keyboard mode: up, and the countdown does not run.
        Assert.True(Step_(state, 20000, False, False, True, False, True))
        Assert.Equal(20000L, state.LastActivity)
        ' The same hold with the window deactivated: it drops (only over/pinned survive that).
        Assert.False(Step_(state, 20001, False, False, True, False, False))
    End Sub

    <Fact>
    Public Sub Hot_zone_and_pin_reveal_and_keep_the_panel_up()
        Dim state As New TickState With {.Wanted = False, .LastActivity = 0}
        Assert.True(Step_(state, 5000, False, False, False, True, True))
        Assert.Equal(5000L, state.LastActivity)
        ' Pinned stays up whatever else is true - even an inactive window.
        Assert.True(Step_(state, 99000, True, False, False, False, False))
        Assert.Equal(99000L, state.LastActivity)
    End Sub

    <Fact>
    Public Sub A_hold_reveals_a_hidden_panel_and_a_quiet_tick_keeps_it_hidden()
        Dim state As New TickState With {.Wanted = False, .LastActivity = 0}
        ' A hold (open popup, keyboard mode) summons a hidden panel at once - that is how F10 works.
        Assert.True(Step_(state, 1000, False, False, True, False, True))
        Assert.Equal(1000L, state.LastActivity)
        ' With nothing holding it and the pointer away, it stays hidden for good.
        Dim quiet As New TickState With {.Wanted = False, .LastActivity = 0}
        Assert.False(Step_(quiet, 1000, False, False, False, False, True))
        Assert.False(Step_(quiet, 900000, False, False, False, False, True))
    End Sub

    <Fact>
    Public Sub Surface_without_holds_is_not_summoned_by_unrelated_popups()
        ' The recipients overlay carries no holds: an open popup on the toolbar must not reveal it.
        Dim state As New TickState With {.Wanted = False, .LastActivity = 0}
        state.Wanted = Step_(state, 1000, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=True)
        Assert.False(state.Wanted)
        ' Reveal by pointer hotZone still works.
        state.Wanted = Step_(state, 2000, pinned:=False, over:=False, hold:=False, hotZone:=True, active:=True)
        Assert.True(state.Wanted)
        ' Leaves the hotZone: stays wanted for the 5-second countdown.
        state.Wanted = Step_(state, 2000 + ChromeMetrics.PanelHideDelayMilliseconds - 1, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=True)
        Assert.True(state.Wanted)
        ' Past 5 seconds: hides.
        state.Wanted = Step_(state, 2000 + ChromeMetrics.PanelHideDelayMilliseconds, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=True)
        Assert.False(state.Wanted)
    End Sub

    ' --- the fade step ----------------------------------------------------------------------

    <Fact>
    Public Sub Fade_moves_half_way_in_half_the_fade_time_and_never_overshoots()
        Assert.Equal(0.5R, ChromeAutoHide.NextAlpha(1.0R, 0.0R, True, ChromeMetrics.FadeMilliseconds \ 2), 10)
        Assert.Equal(1.0R, ChromeAutoHide.NextAlpha(1.0R, 0.0R, True, ChromeMetrics.FadeMilliseconds * 10), 10)
        Assert.Equal(0.5R, ChromeAutoHide.NextAlpha(0.0R, 1.0R, True, ChromeMetrics.FadeMilliseconds \ 2), 10)
        Assert.Equal(0.0R, ChromeAutoHide.NextAlpha(0.0R, 1.0R, True, ChromeMetrics.FadeMilliseconds * 10), 10)
    End Sub

    <Fact>
    Public Sub Without_animation_the_alpha_jumps_and_a_transition_tick_moves_nothing()
        Assert.Equal(1.0R, ChromeAutoHide.NextAlpha(1.0R, 0.25R, False, 0), 10)
        Assert.Equal(0.0R, ChromeAutoHide.NextAlpha(0.0R, 0.75R, False, 150), 10)
        Assert.Equal(0.5R, ChromeAutoHide.NextAlpha(1.0R, 0.5R, True, 0), 10)
    End Sub

    ' --- the pin algebra the overlay follows (117 Ф-2, 2026-10-04 revision) -------------------

    <Fact>
    Public Sub Panel_pin_truth_table_global_switch_or_the_surface_own_pin()
        For Each globalOn In New Boolean() {False, True}
            For Each row1 In New Boolean() {False, True}
                For Each row2 In New Boolean() {False, True}
                    For Each statusOn In New Boolean() {False, True}
                        For Each overlay In New Boolean() {False, True}
                            Dim state As New ChromeAutoHide.ChromePinState With {
                                .GlobalPinned = globalOn, .Row1Pinned = row1,
                                .Row2Pinned = row2, .StatusPinned = statusOn, .OverlayPinned = overlay}
                            Assert.Equal(globalOn OrElse row1, ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
                            Assert.Equal(globalOn OrElse row2, ChromeAutoHide.PanelPinned(state, "chrome_Row2"))
                            Assert.Equal(globalOn OrElse statusOn, ChromeAutoHide.PanelPinned(state, "chrome_Status"))
                            ' The destination table is a fourth floating surface with a pin of its own.
                            Assert.Equal(globalOn OrElse overlay, ChromeAutoHide.PanelPinned(state, "recipients_Overlay"))
                        Next
                    Next
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub Unpinning_one_panel_while_the_global_switch_is_on_splits_it_into_three_pins_minus_one()
        Dim state As New ChromeAutoHide.ChromePinState With {.GlobalPinned = True}
        ' Acceptance 117.4: the click must do something visible - the all-switch becomes the three
        ' individual pins minus the clicked panel.
        state = ChromeAutoHide.TogglePin(state, "chrome_Row1")
        Assert.False(state.GlobalPinned)
        Assert.False(state.Row1Pinned)
        Assert.True(state.Row2Pinned)
        Assert.True(state.StatusPinned)
        ' The table keeps its own pin untouched: the split no longer speaks for it.
        Assert.False(state.OverlayPinned)
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Row2"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "recipients_Overlay"))
        ' Pinning the missing panel by hand brings it back.
        state = ChromeAutoHide.TogglePin(state, "chrome_Row1")
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
    End Sub

    <Fact>
    Public Sub Pin_clicks_off_the_global_switch_turn_a_single_own_pin()
        Dim state As New ChromeAutoHide.ChromePinState
        state = ChromeAutoHide.TogglePin(state, "chrome_Status")
        Assert.False(state.GlobalPinned)
        Assert.True(state.StatusPinned)
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Status"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
        ' And the same click again unpins it.
        state = ChromeAutoHide.TogglePin(state, "chrome_Status")
        Assert.False(state.StatusPinned)
        ' The table's corner pin works the same way, by its window name.
        state = ChromeAutoHide.TogglePin(state, "recipients_Overlay")
        Assert.True(state.OverlayPinned)
        Assert.True(ChromeAutoHide.PanelPinned(state, "recipients_Overlay"))
    End Sub

    ' --- the document panel is an explicit surface of the same algebra (280) --------------------

    <Fact>
    Public Sub The_document_panel_answers_from_its_own_pin_never_from_the_status_fallback()
        Dim state As New ChromeAutoHide.ChromePinState With {.StatusPinned = True}
        Assert.False(ChromeAutoHide.OwnPin(state, "chrome_Document"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Document"))
        state = New ChromeAutoHide.ChromePinState With {.DocumentPinned = True}
        Assert.True(ChromeAutoHide.OwnPin(state, "chrome_Document"))
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Document"))
        ' Its switch speaks for it alone.
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Status"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row2"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_WindowControls"))
    End Sub

    <Fact>
    Public Sub A_pin_click_on_the_document_panel_turns_only_its_own_switch()
        Dim state As New ChromeAutoHide.ChromePinState
        state = ChromeAutoHide.TogglePin(state, "chrome_Document")
        Assert.True(state.DocumentPinned)
        Assert.False(state.StatusPinned)
        Assert.False(state.GlobalPinned)
        state = ChromeAutoHide.TogglePin(state, "chrome_Document")
        Assert.False(state.DocumentPinned)
        Assert.False(state.StatusPinned)
    End Sub

    <Fact>
    Public Sub The_global_switch_holds_the_document_panel_and_a_split_keeps_it_pinned()
        Dim state As New ChromeAutoHide.ChromePinState With {.GlobalPinned = True}
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Document"))
        ' Unpinning another surface converts the all-switch into every own pin minus the clicked one.
        Dim split = ChromeAutoHide.TogglePin(state, "chrome_Row1")
        Assert.False(split.GlobalPinned)
        Assert.True(split.DocumentPinned)
        Assert.True(ChromeAutoHide.PanelPinned(split, "chrome_Document"))
        ' Unpinning the document panel itself leaves the others up.
        Dim own = ChromeAutoHide.TogglePin(state, "chrome_Document")
        Assert.False(own.DocumentPinned)
        Assert.False(ChromeAutoHide.PanelPinned(own, "chrome_Document"))
        Assert.True(own.Row1Pinned AndAlso own.Row2Pinned AndAlso own.StatusPinned AndAlso own.WindowControlsPinned)
    End Sub

    ' --- the transport bar is an explicit surface of the same algebra (FMSWIN-0984) --------

    <Fact>
    Public Sub The_transport_bar_answers_from_its_own_pin_never_from_the_status_fallback()
        Dim state As New ChromeAutoHide.ChromePinState With {.StatusPinned = True}
        Assert.False(ChromeAutoHide.OwnPin(state, "chrome_Transport"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Transport"))
        state = New ChromeAutoHide.ChromePinState With {.TransportPinned = True}
        Assert.True(ChromeAutoHide.OwnPin(state, "chrome_Transport"))
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Transport"))
        ' Its switch speaks for it alone.
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Status"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row1"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Row2"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_WindowControls"))
        Assert.False(ChromeAutoHide.PanelPinned(state, "chrome_Document"))
    End Sub

    <Fact>
    Public Sub A_pin_click_on_the_transport_bar_turns_only_its_own_switch()
        Dim state As New ChromeAutoHide.ChromePinState
        state = ChromeAutoHide.TogglePin(state, "chrome_Transport")
        Assert.True(state.TransportPinned)
        Assert.False(state.StatusPinned)
        Assert.False(state.GlobalPinned)
        state = ChromeAutoHide.TogglePin(state, "chrome_Transport")
        Assert.False(state.TransportPinned)
        Assert.False(state.StatusPinned)
    End Sub

    <Fact>
    Public Sub The_global_switch_holds_the_transport_bar_and_a_split_keeps_it_pinned()
        Dim state As New ChromeAutoHide.ChromePinState With {.GlobalPinned = True}
        Assert.True(ChromeAutoHide.PanelPinned(state, "chrome_Transport"))
        ' Unpinning another surface converts the all-switch into every own pin minus the clicked one.
        Dim split = ChromeAutoHide.TogglePin(state, "chrome_Row1")
        Assert.False(split.GlobalPinned)
        Assert.True(split.TransportPinned)
        Assert.True(ChromeAutoHide.PanelPinned(split, "chrome_Transport"))
        ' Unpinning the transport bar itself leaves the others up.
        Dim own = ChromeAutoHide.TogglePin(state, "chrome_Transport")
        Assert.False(own.TransportPinned)
        Assert.False(ChromeAutoHide.PanelPinned(own, "chrome_Transport"))
        Assert.True(own.Row1Pinned AndAlso own.Row2Pinned AndAlso own.StatusPinned AndAlso
                    own.WindowControlsPinned AndAlso own.DocumentPinned)
        ' The overlay still keeps its own pin untouched by the split.
        Assert.False(own.OverlayPinned)
    End Sub

    ' --- a window with no media holds its panels (125 UX-313m) -------------------------------

    <Fact>
    Public Sub An_empty_window_holds_its_panels_only_after_the_hand_over_delay()
        Dim since As Long = -1L
        Dim delay As Integer = ChromeMetrics.EmptyWindowHoldDelayMilliseconds
        ' The first tick of an empty window starts the clock and holds nothing yet.
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 1000, since))
        Assert.Equal(1000L, since)
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 1000 + delay - 1, since))
        Assert.True(ChromeAutoHide.HoldsForEmptyWindow(False, 1000 + delay, since))
        ' ... and keeps holding for as long as the window stays empty.
        Assert.True(ChromeAutoHide.HoldsForEmptyWindow(False, 900000, since))
        Assert.Equal(1000L, since)
    End Sub

    <Fact>
    Public Sub Media_on_screen_releases_the_hold_and_the_next_empty_spell_starts_a_fresh_clock()
        Dim since As Long = 5000L
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(True, 9000, since))
        Assert.Equal(-1L, since)
        ' A picture hands over to a video: a gap shorter than the delay never raises the panels.
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 20000, since))
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 20000 + ChromeMetrics.EmptyWindowHoldDelayMilliseconds \ 2, since))
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(True, 20000 + ChromeMetrics.EmptyWindowHoldDelayMilliseconds \ 2 + 50, since))
        ' Emptied again later: the countdown is from the NEW start, not from the first one.
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 40000, since))
        Assert.False(ChromeAutoHide.HoldsForEmptyWindow(False, 40000 + ChromeMetrics.EmptyWindowHoldDelayMilliseconds - 1, since))
        Assert.True(ChromeAutoHide.HoldsForEmptyWindow(False, 40000 + ChromeMetrics.EmptyWindowHoldDelayMilliseconds, since))
    End Sub

    <Fact>
    Public Sub The_empty_window_hold_is_a_hold_not_a_pin_and_ends_with_the_countdown_once_media_appears()
        Dim state As New TickState With {.Wanted = False, .LastActivity = 0}
        ' Held: the panels come up in an active window, with nothing else asking for them ...
        Assert.True(Step_(state, 2000, pinned:=False, over:=False, hold:=True, hotZone:=False, active:=True))
        ' ... and a window that is not in use drops them, like every other hold.
        Assert.False(Step_(state, 2100, pinned:=False, over:=False, hold:=True, hotZone:=False, active:=False))
        ' Media arrives: the hold ends at the tick it appears, and the ordinary five seconds run from there.
        state.Wanted = True
        state.LastActivity = 3000
        Assert.True(Step_(state, 3000 + ChromeMetrics.PanelHideDelayMilliseconds - 1, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=True))
        Assert.False(Step_(state, 3000 + ChromeMetrics.PanelHideDelayMilliseconds, pinned:=False, over:=False, hold:=False, hotZone:=False, active:=True))
    End Sub

    ' --- the popup menu's dismissal on an activation change (ChromeMenu.PreFilterMessage) ----

    ''' <summary>The window set at the moment the popup opens: argument order is openForeground,
    ''' currentForeground, then the viewer's and its owned forms' handles. Returns whether the
    ''' popup survives this poll of the foreground window.</summary>
    Private Shared Function Survives(openForeground As IntPtr, currentForeground As IntPtr,
                                     viewer As IntPtr, ParamArray owned() As IntPtr) As Boolean
        Dim all As New List(Of IntPtr)() From {viewer}
        all.AddRange(owned)
        Return Not ChromeAutoHide.ShouldPopupCloseOnActivationChange(openForeground, currentForeground, all)
    End Function

    <Fact>
    Public Sub A_press_outside_an_open_popup_is_consumed_and_nothing_else_is()
        Assert.True(ChromeAutoHide.ShouldConsumePressThatClosesPopup(True, True))
        Assert.False(ChromeAutoHide.ShouldConsumePressThatClosesPopup(True, False))
        Assert.False(ChromeAutoHide.ShouldConsumePressThatClosesPopup(False, True))
        Assert.False(ChromeAutoHide.ShouldConsumePressThatClosesPopup(False, False))
    End Sub

    <Fact>
    Public Sub A_popup_from_a_background_viewer_survives_until_the_foreground_moves()
        Dim viewer As New IntPtr(100)
        Dim browser As New IntPtr(200)
        ' The menu opened from a no-activate panel while the browser was foreground: the static
        ' "the viewer is not focused" must not close it - that state IS how it opens.
        Assert.True(Survives(browser, browser, viewer))
        ' The foreground moving to the viewer (or an owned form) keeps it up.
        Assert.True(Survives(browser, viewer, viewer))
        Assert.True(Survives(browser, browser, viewer, New IntPtr(300)))
        Assert.True(Survives(viewer, New IntPtr(300), viewer, New IntPtr(300)))
        ' The foreground moving to yet another foreign window closes it.
        Assert.False(Survives(browser, New IntPtr(400), viewer))
        Assert.False(Survives(viewer, browser, viewer))
    End Sub

    <Fact>
    Public Sub A_popup_survives_a_foreground_that_vanishes_to_nothing_only_when_it_had_none()
        Dim viewer As New IntPtr(100)
        ' Nothing was foreground when it opened and nothing is now: no change, stay.
        Assert.True(Survives(IntPtr.Zero, IntPtr.Zero, viewer))
        ' The foreground window disappeared (its app closed): treat it as a move away.
        Assert.False(Survives(viewer, IntPtr.Zero, viewer))
    End Sub

    ' --- scale-preview hold, chrome ceiling selection, and ink insertion (FMSWIN-0590) ---

    <Fact>
    Public Sub Scale_preview_hold_stays_active_only_until_expiry()
        Assert.False(ChromeAutoHide.ScalePreviewHeld(1000, -1L))
        Assert.True(ChromeAutoHide.ScalePreviewHeld(1000, 6000))
        Assert.True(ChromeAutoHide.ScalePreviewHeld(5999, 6000))
        Assert.False(ChromeAutoHide.ScalePreviewHeld(6000, 6000))
        Assert.False(ChromeAutoHide.ScalePreviewHeld(7000, 6000))
    End Sub

    <Fact>
    Public Sub Select_chrome_ceiling_anchors_below_nearest_visible_non_chrome_window_in_same_band()
        Dim panelHost As New IntPtr(101)
        Dim panelInk As New IntPtr(102)
        Dim settings As New IntPtr(200)
        Dim hiddenDialog As New IntPtr(201)
        Dim otherTopMost As New IntPtr(300)
        Dim chromeHandles As IntPtr() = {panelHost, panelInk}

        ' Empty or chrome-only windows above viewer -> IntPtr.Zero (HWND_TOP).
        Assert.Equal(IntPtr.Zero, ChromeAutoHide.SelectChromeCeiling(False, Nothing, chromeHandles))
        Dim onlyChrome = New ChromeAutoHide.ChromeWindowBandEntry() {
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = panelHost, .Visible = True, .TopMost = False},
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = panelInk, .Visible = True, .TopMost = False}
        }
        Assert.Equal(IntPtr.Zero, ChromeAutoHide.SelectChromeCeiling(False, onlyChrome, chromeHandles))

        ' Hidden covering windows are skipped; Settings above chrome in the same band becomes the ceiling.
        Dim withSettings = New ChromeAutoHide.ChromeWindowBandEntry() {
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = panelHost, .Visible = True, .TopMost = False},
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = hiddenDialog, .Visible = False, .TopMost = False},
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = settings, .Visible = True, .TopMost = False}
        }
        Assert.Equal(settings, ChromeAutoHide.SelectChromeCeiling(False, withSettings, chromeHandles))

        ' Works identically when the viewer's own band is topmost.
        Dim withTopMostSettings = New ChromeAutoHide.ChromeWindowBandEntry() {
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = settings, .Visible = True, .TopMost = True}
        }
        Assert.Equal(settings, ChromeAutoHide.SelectChromeCeiling(True, withTopMostSettings, chromeHandles))

        ' Band boundary stops the walk without returning a foreign-band window.
        Dim acrossBands = New ChromeAutoHide.ChromeWindowBandEntry() {
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = panelHost, .Visible = True, .TopMost = False},
            New ChromeAutoHide.ChromeWindowBandEntry With {.Handle = otherTopMost, .Visible = True, .TopMost = True}
        }
        Assert.Equal(IntPtr.Zero, ChromeAutoHide.SelectChromeCeiling(False, acrossBands, chromeHandles))
    End Sub

    <Fact>
    Public Sub Ink_insert_after_keeps_ink_directly_above_host_without_crossing_bands()
        Dim ink As New IntPtr(102)
        Dim settings As New IntPtr(200)
        Dim needsRestack As Boolean = True

        ' Already directly above host -> no restack needed.
        Assert.Equal(IntPtr.Zero, ChromeAutoHide.InkInsertAfter(ink, ink, False, False, needsRestack))
        Assert.False(needsRestack)

        ' Settings sits directly above host -> insert directly above host (below Settings).
        Assert.Equal(settings, ChromeAutoHide.InkInsertAfter(ink, settings, False, False, needsRestack))
        Assert.True(needsRestack)

        ' Previous neighbour above host belongs to another z-order band -> fall back to HWND_TOP inside host's band.
        Assert.Equal(IntPtr.Zero, ChromeAutoHide.InkInsertAfter(ink, settings, True, False, needsRestack))
        Assert.True(needsRestack)
    End Sub

End Class
#End If
