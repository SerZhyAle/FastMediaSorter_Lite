#If Not NETFRAMEWORK Then
Option Strict On

''' <summary>
''' The pure half of the chrome's auto-hide cycle (117). The tick in <c>Main_Form.Chrome.vb</c>
''' feeds it the clock and the pointer state; everything that decides whether a surface is up -
''' the leave-to-hide countdown, the fade arithmetic and the pin algebra shared by the panels
''' and the recipients overlay - lives here, with no window and no timer, so tests can run the
''' cycle at any timestamp. Whole-file "#If Not NETFRAMEWORK", like the rest of the chrome.
''' </summary>
Friend NotInheritable Class ChromeAutoHide

    Private Sub New()
    End Sub

    ''' <summary>One surface's hide/reveal decision for a single tick. The countdown to hide starts
    ''' at the moment the pointer leaves (the caller refreshes <paramref name="lastActivityMs"/> for
    ''' as long as the surface is held up, so on the leave tick the countdown is zero) and runs for
    ''' <see cref="ChromeMetrics.PanelHideDelayMilliseconds"/>; re-entry, a hold or a reveal from the
    ''' hot zone cancels it. Precedence: pinned stays up regardless of activation; while the window
    ''' is inactive a hidden unpinned surface is never revealed (only an already-wanted surface with
    ''' the pointer actually on it survives); while active, over / hot zone / hold refresh and keep
    ''' it up. Returns the new wanted; <paramref name="lastActivityMs"/> is refreshed in place.</summary>
    Public Shared Function NextWanted(nowMs As Long,
                                      wanted As Boolean,
                                      ByRef lastActivityMs As Long,
                                      pinned As Boolean,
                                      over As Boolean,
                                      hold As Boolean,
                                      hotZoneReveal As Boolean,
                                      windowActive As Boolean) As Boolean
        If pinned Then
            lastActivityMs = nowMs
            Return True
        End If
        ' Unpinned and the window not in use: never reveal a hidden surface, and drop an open one
        ' unless the pointer is already resting on it (caller gates over on the window under cursor).
        If Not windowActive Then
            If wanted AndAlso over Then
                lastActivityMs = nowMs
                Return True
            End If
            Return False
        End If
        If over OrElse hotZoneReveal OrElse hold Then
            lastActivityMs = nowMs
            Return True
        End If
        If wanted AndAlso (nowMs - lastActivityMs) >= ChromeMetrics.PanelHideDelayMilliseconds Then Return False
        Return wanted
    End Function

    ''' <summary>Whether the top-level window under the pointer belongs to the viewer or one of its
    ''' floating chrome surfaces. A foreign application, Settings or any other dialog covering the
    ''' viewer has a root handle outside <paramref name="viewerSurfaceRoots"/>, so the tick neither
    ''' treats the pointer as over a panel nor fires its hot zone.</summary>
    Public Shared Function PointerTargetsViewerSurface(rootWindowUnderPointer As IntPtr,
                                                       viewerSurfaceRoots As IEnumerable(Of IntPtr)) As Boolean
        If rootWindowUnderPointer = IntPtr.Zero OrElse viewerSurfaceRoots Is Nothing Then Return False
        For Each handle As IntPtr In viewerSurfaceRoots
            If handle <> IntPtr.Zero AndAlso handle = rootWindowUnderPointer Then Return True
        Next
        Return False
    End Function

    ''' <summary>Snapshot of a top-level window seen while walking above the viewer in z-order.</summary>
    Public Structure ChromeWindowBandEntry
        Public Handle As IntPtr
        Public Visible As Boolean
        Public TopMost As Boolean
    End Structure

    ''' <summary>Whether a live scale preview from Settings still holds unpinned floating panels visible
    ''' while another window (Settings) holds foreground focus.</summary>
    Public Shared Function ScalePreviewHeld(nowMs As Long, previewUntilMs As Long) As Boolean
        Return previewUntilMs >= 0L AndAlso nowMs < previewUntilMs
    End Function

    ''' <summary>Finds the lowest visible non-chrome window above the viewer in the viewer's own z-order band
    ''' (such as Settings or an open dialog). Inserting a floating chrome surface after this handle keeps it
    ''' above the viewer without rising above covering windows. Returns <see cref="IntPtr.Zero"/> (HWND_TOP)
    ''' when no covering window stands above the viewer in the same band.</summary>
    Public Shared Function SelectChromeCeiling(ownerTopMost As Boolean,
                                               windowsAboveOwner As IEnumerable(Of ChromeWindowBandEntry),
                                               chromeSurfaceHandles As IEnumerable(Of IntPtr)) As IntPtr
        If windowsAboveOwner Is Nothing Then Return IntPtr.Zero
        For Each entry As ChromeWindowBandEntry In windowsAboveOwner
            If entry.Handle = IntPtr.Zero OrElse entry.TopMost <> ownerTopMost Then Return IntPtr.Zero
            If Not entry.Visible Then Continue For
            If PointerTargetsViewerSurface(entry.Handle, chromeSurfaceHandles) Then Continue For
            Return entry.Handle
        Next
        Return IntPtr.Zero
    End Function

    ''' <summary>Computes the <c>hWndInsertAfter</c> handle to place a translucent ink window directly above
    ''' its host panel without crossing z-order bands. Sets <paramref name="needsRestack"/> to False when the
    ''' ink window is already immediately above <paramref name="prevAboveHost"/>.</summary>
    Public Shared Function InkInsertAfter(inkHandle As IntPtr,
                                          prevAboveHost As IntPtr,
                                          prevTopMost As Boolean,
                                          hostTopMost As Boolean,
                                          ByRef needsRestack As Boolean) As IntPtr
        If inkHandle <> IntPtr.Zero AndAlso prevAboveHost = inkHandle Then
            needsRestack = False
            Return IntPtr.Zero
        End If
        needsRestack = True
        If prevAboveHost <> IntPtr.Zero AndAlso prevTopMost <> hostTopMost Then Return IntPtr.Zero
        Return prevAboveHost
    End Function

    ''' <summary>The popup menu's dismissal rule for one poll of the foreground window (see
    ''' <c>ChromeMenu.PreFilterMessage</c>). The menu opens from no-activate panels, so the viewer
    ''' may be a background window for the menu's whole life: what closes it is the foreground
    ''' MOVING to a window that is neither the one it opened over nor one of the viewer's owned
    ''' forms - not the static fact that the viewer holds no focus.</summary>
    ''' <param name="ownedHandles">The viewer's own handle followed by its owned forms' handles.</param>
    Public Shared Function ShouldPopupCloseOnActivationChange(openForeground As IntPtr,
                                                              currentForeground As IntPtr,
                                                              ownedHandles As IEnumerable(Of IntPtr)) As Boolean
        If currentForeground = openForeground Then Return False
        If ownedHandles IsNot Nothing Then
            For Each handle As IntPtr In ownedHandles
                If handle <> IntPtr.Zero AndAlso handle = currentForeground Then Return False
            Next
        End If
        Return True
    End Function

    ''' <summary>A window with nothing to show holds its panels up (125 UX-313m): on the first run, or after the
    ''' last file of a folder has gone, there is no picture for a panel to cover and the window's only commands
    ''' (choose a file, choose a folder) are on them - a bar that waits for the pointer to find a 48 px band at
    ''' the top is a window with no way in. It is a HOLD, not a pin: it keeps the panels up while the window is
    ''' in use, the pin buttons keep telling the stored preference, and the ordinary countdown takes over from the
    ''' moment media appears. <paramref name="emptySinceMs"/> is the caller's own field (-1 = media is on screen):
    ''' a window is "empty" only after it has been so for <see cref="ChromeMetrics.EmptyWindowHoldDelayMilliseconds"/>,
    ''' so the gap while one file hands over to a file of another kind never raises the panels.</summary>
    Public Shared Function HoldsForEmptyWindow(mediaOnScreen As Boolean, nowMs As Long, ByRef emptySinceMs As Long) As Boolean
        If mediaOnScreen Then
            emptySinceMs = -1L
            Return False
        End If
        If emptySinceMs < 0L Then emptySinceMs = nowMs
        Return nowMs - emptySinceMs >= ChromeMetrics.EmptyWindowHoldDelayMilliseconds
    End Function

    ''' <summary>Whether the status panel is held up by a file operation (the "show operations in the status line"
    ''' setting). Up while any operation is queued or running, and for
    ''' <see cref="ChromeMetrics.FileOperationRevealMilliseconds"/> after the last one was started or finished -
    ''' so a quick run of keys keeps ONE showing that ends a fixed time after the final press, instead of a
    ''' flash per press. <paramref name="lastOperationMs"/> is the chrome clock's reading then, -1 = none yet.
    ''' Off means off: the panel keeps its ordinary pin / pointer / text-change rules.</summary>
    Public Shared Function FileOperationRevealHeld(enabled As Boolean,
                                                   nowMs As Long,
                                                   lastOperationMs As Long,
                                                   operationsInFlight As Integer) As Boolean
        If Not enabled Then Return False
        If operationsInFlight > 0 Then Return True
        If lastOperationMs < 0L Then Return False
        Return nowMs - lastOperationMs < ChromeMetrics.FileOperationRevealMilliseconds
    End Function

    ''' <summary>Where the reveal zone of the TOP rows ends: the bottom of the lowest of them plus the zone
    ''' margin, for every top row alike. Each row used to measure from its own bottom, so row 2 (which sits
    ''' below row 1) hung alone in the band between the two zones (125 UX-308).</summary>
    Public Shared Function TopHotZoneBottom(panelBottoms As IEnumerable(Of Integer), zoneMargin As Integer) As Integer
        Dim lowest As Integer = Integer.MinValue
        If panelBottoms IsNot Nothing Then
            For Each bottom As Integer In panelBottoms
                If bottom > lowest Then lowest = bottom
            Next
        End If
        If lowest = Integer.MinValue Then lowest = 0
        Return lowest + zoneMargin
    End Function

    ''' <summary>Whether a mouse press belongs to the popup that it closes (UX-103 of 123): a press outside
    ''' a visible popup dismisses it and goes no further, so a click-away never flips a file or pauses a
    ''' video. A press with no popup open, or one inside the popup, is none of this rule's business.</summary>
    Public Shared Function ShouldConsumePressThatClosesPopup(popupWasVisible As Boolean, pressIsOutside As Boolean) As Boolean
        Return popupWasVisible AndAlso pressIsOutside
    End Function

    ''' <summary>One fade step toward the target. Without animation (reduce motion, high contrast)
    ''' the alpha jumps. <paramref name="fadeElapsedMs"/> is the time since the previous tick, and
    ''' the caller passes 0 on the tick a transition starts, because the idle poll that noticed the
    ''' change is not part of the fade.</summary>
    Public Shared Function NextAlpha(target As Double,
                                     alpha As Double,
                                     fadeAllowed As Boolean,
                                     fadeElapsedMs As Integer) As Double
        If Not fadeAllowed Then Return target
        If alpha < target Then Return Math.Min(target, alpha + fadeElapsedMs / CDbl(ChromeMetrics.FadeMilliseconds))
        If alpha > target Then Return Math.Max(target, alpha - fadeElapsedMs / CDbl(ChromeMetrics.FadeMilliseconds))
        Return alpha
    End Function

    ''' <summary>The persisted pin switches, as one value - the algebra below and the tests
    ''' both read and write it as a whole.</summary>
    Public Structure ChromePinState
        Public GlobalPinned As Boolean
        Public Row1Pinned As Boolean
        Public Row2Pinned As Boolean
        Public StatusPinned As Boolean
        ''' <summary>The recipients overlay's own pin (2026-10-04 revision of 117 Ф-2): it is a
        ''' fourth floating surface with a corner pin of its own, not a rider on the panels'.</summary>
        Public OverlayPinned As Boolean
        ''' <summary>The window-controls panel's own pin (188 §4): a fifth floating surface,
        ''' mapped explicitly below - the unknown-name fallback must never reach it.</summary>
        Public WindowControlsPinned As Boolean
        ''' <summary>The document panel's own pin (specification 280): a sixth floating surface for
        ''' the PDF, EPUB, HTML and text readers, mapped explicitly below - the unknown-name fallback
        ''' must never reach it.</summary>
        Public DocumentPinned As Boolean
        ''' <summary>The video transport bar's own pin (FMSWIN-0984): a seventh floating surface, mapped
        ''' explicitly below - the unknown-name fallback must never reach it. The bar is a ChromeHost
        ''' of ordinary controls, not a ChromeSurface, so its pin button lives in its own row.</summary>
        Public TransportPinned As Boolean
    End Structure

    ''' <summary>A panel's own pin - the corner button's switch - by the panel's name. The
    ''' recipients overlay answers by its window name, exactly like a panel.</summary>
    Public Shared Function OwnPin(state As ChromePinState, panelName As String) As Boolean
        Select Case panelName
            Case "chrome_Row1" : Return state.Row1Pinned
            Case "chrome_Row2" : Return state.Row2Pinned
            Case "recipients_Overlay" : Return state.OverlayPinned
            Case "chrome_WindowControls" : Return state.WindowControlsPinned
            Case "chrome_Document" : Return state.DocumentPinned
            Case "chrome_Transport" : Return state.TransportPinned
            Case Else : Return state.StatusPinned
        End Select
    End Function

    Private Shared Sub SetOwnPin(ByRef state As ChromePinState, panelName As String, value As Boolean)
        Select Case panelName
            Case "chrome_Row1" : state.Row1Pinned = value
            Case "chrome_Row2" : state.Row2Pinned = value
            Case "recipients_Overlay" : state.OverlayPinned = value
            Case "chrome_WindowControls" : state.WindowControlsPinned = value
            Case "chrome_Document" : state.DocumentPinned = value
            Case "chrome_Transport" : state.TransportPinned = value
            Case Else : state.StatusPinned = value
        End Select
    End Sub

    ''' <summary>Whether a panel stays up: the global switch, or its own pin.</summary>
    Public Shared Function PanelPinned(state As ChromePinState, panelName As String) As Boolean
        Return state.GlobalPinned OrElse OwnPin(state, panelName)
    End Function

    ''' <summary>A pin button's click (117, the <c>ChromeTogglePin</c> rule). While the global
    ''' switch is on, unpinning one surface converts the switch into the individual pins of all the
    ''' others minus this one - otherwise the click would do nothing visible. Pinning an unpinned
    ''' surface sets its own pin. The window-controls panel and the transport bar join the split like a panel
    ''' (188 §4, FMSWIN-0984): unpinning another surface leaves their effective pinned state alone.</summary>
    Public Shared Function TogglePin(state As ChromePinState, panelName As String) As ChromePinState
        Dim result As ChromePinState = state
        If PanelPinned(state, panelName) Then
            If state.GlobalPinned Then
                result.GlobalPinned = False
                result.Row1Pinned = True
                result.Row2Pinned = True
                result.StatusPinned = True
                result.WindowControlsPinned = True
                result.DocumentPinned = True
                result.TransportPinned = True
            End If
            SetOwnPin(result, panelName, False)
        Else
            SetOwnPin(result, panelName, True)
        End If
        Return result
    End Function

End Class
#End If
