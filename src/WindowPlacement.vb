#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' Window geometry arithmetic behind APP-BEHAVIOUR rule 10, kept free of any window so
''' it is testable without a display (028_SPECIFICATION_CONTRACT_SYNC_DESKTOP_APP_UX.md
''' Ф-2). Two questions, both easy to get wrong in a way nobody notices until it happens
''' to a user:
'''
'''   * which rectangle to REMEMBER - a maximized or full-screen window reports the
'''     screen's rectangle, and writing that over the normal one means the window has
'''     forgotten its size the next time it is un-maximized;
'''   * where to PUT a remembered rectangle - one that lands on no display (the monitor
'''     it was on is gone) is moved to the nearest surviving display, silently, rather
'''     than to a fixed default.
'''
''' Modern build only: the x86 fallback keeps its historical placement under a dated
''' exception (maintenance policy, CLAUDE.md "Two builds, one source tree").
''' </summary>
Friend NotInheritable Class WindowPlacement

    Private Sub New()
    End Sub

    ''' <summary>The remembered window state, as written to the registry.</summary>
    Friend Const StateNormal As String = "normal"
    Friend Const StateMaximized As String = "maximized"
    Friend Const StateFullScreen As String = "fullscreen"

    ''' <summary>
    ''' The rectangle to remember: the window's own bounds when it is in the normal state,
    ''' its restore bounds otherwise. A maximized, full-screen or minimized window never
    ''' overwrites the remembered normal rectangle.
    ''' </summary>
    Friend Shared Function NormalRectangle(state As FormWindowState, bounds As Rectangle, restoreBounds As Rectangle) As Rectangle
        If state = FormWindowState.Normal Then Return bounds
        ' RestoreBounds is empty for a window that was never shown normal; the current
        ' bounds are then the only rectangle there is.
        If restoreBounds.Width <= 0 OrElse restoreBounds.Height <= 0 Then Return bounds
        Return restoreBounds
    End Function

    ''' <summary>
    ''' Where a remembered rectangle goes on the displays that exist now.
    '''
    ''' A rectangle whose TITLE BAR is on a display - its top edge inside a working area
    ''' and a grab-able stretch of the strip below it visible - stays exactly where it
    ''' was, provided it is not larger than the working area holding most of it and the
    ''' right end of its title strip (where the Close button sits) stays reachable on a
    ''' display. Otherwise it is clamped into that working area. Overlapping a display
    ''' with the body alone is not enough: a window saved straddling two stacked monitors,
    ''' the upper one since removed, overlaps the survivor widely with its title bar off
    ''' every screen (audit B-16). Anything else is moved onto the nearest display's
    ''' working area, keeping its size when it fits and its offset from that area's edge
    ''' when it can. With no display information at all the rectangle is returned unchanged.
    ''' </summary>
    Friend Shared Function Place(saved As Rectangle, workAreas As IList(Of Rectangle)) As Rectangle
        If workAreas Is Nothing OrElse workAreas.Count = 0 Then Return saved

        Dim matched As Boolean = False
        Dim bestArea As Rectangle = Rectangle.Empty
        Dim bestOverlap As Long = -1
        For Each area In workAreas
            If TitleBarOn(saved, area) Then
                Dim overlap As Long = OverlapArea(saved, area)
                If Not matched OrElse overlap > bestOverlap Then
                    matched = True
                    bestArea = area
                    bestOverlap = overlap
                End If
            End If
        Next

        If matched Then
            If saved.Width <= bestArea.Width AndAlso saved.Height <= bestArea.Height AndAlso TitleBarRightOnAny(saved, workAreas) Then
                Return saved
            End If
            Return ClampInto(saved, bestArea)
        End If

        Dim nearest = workAreas(0)
        Dim best = Long.MaxValue
        For Each area In workAreas
            Dim d = DistanceSquared(area, saved)
            If d < best Then
                best = d
                nearest = area
            End If
        Next
        Return ClampInto(saved, nearest)
    End Function

    ''' <summary>A rectangle moved and, if it must be, shrunk to lie inside <paramref name="area"/>.</summary>
    Friend Shared Function ClampInto(r As Rectangle, area As Rectangle) As Rectangle
        Dim width = Math.Min(r.Width, area.Width)
        Dim height = Math.Min(r.Height, area.Height)
        Dim left = Math.Max(area.Left, Math.Min(r.Left, area.Right - width))
        Dim top = Math.Max(area.Top, Math.Min(r.Top, area.Bottom - height))
        Return New Rectangle(left, top, width, height)
    End Function

    ''' <summary>The smallest size a window may demand of its user on <paramref name="area"/>: the size it asks for,
    ''' but never more than the work area it opens on. A minimum that grows with the interface scale and the Windows
    ''' Text size (150 percent display x 200 percent text = 3.0 x 780 px) can pass the width of the screen, and a
    ''' form is never smaller than its <c>MinimumSize</c>, so a clamp of the size alone leaves the window wider
    ''' than the screen. An empty or unknown area sets no bound; a negative side counts as 0 (no minimum).</summary>
    Friend Shared Function BoundMinimum(desired As Size, area As Rectangle) As Size
        Dim width As Integer = Math.Max(0, desired.Width)
        Dim height As Integer = Math.Max(0, desired.Height)
        If area.Width > 0 Then width = Math.Min(width, area.Width)
        If area.Height > 0 Then height = Math.Min(height, area.Height)
        Return New Size(width, height)
    End Function

    ''' <summary>How much of a window has to be on a display for it to count as on it -
    ''' enough of a title bar to grab.</summary>
    Friend Const MinimumVisible As Integer = 40

    ''' <summary>Height of the strip at the top of a window that is its title bar, for
    ''' the purpose of "can it be grabbed".</summary>
    Friend Const TitleStripHeight As Integer = 30

    ''' <summary>How far above a working area a window's top may sit and still count as on
    ''' it: the invisible resize frame Windows 10+ adds around a window.</summary>
    Friend Const TopFrameTolerance As Integer = 8

    ''' <summary>The window's title strip lies on <paramref name="area"/>: its top edge is
    ''' inside the area (allowing for the invisible frame) with the whole strip above the
    ''' area's bottom, and at least <see cref="MinimumVisible"/> pixels of it are
    ''' horizontally inside.</summary>
    Private Shared Function TitleBarOn(r As Rectangle, area As Rectangle) As Boolean
        If r.Top < area.Top - TopFrameTolerance Then Return False
        If r.Top + TitleStripHeight > area.Bottom Then Return False
        Dim visibleWidth = Math.Min(r.Right, area.Right) - Math.Max(r.Left, area.Left)
        Return visibleWidth >= MinimumVisible
    End Function

    ''' <summary>Area of intersection between two rectangles in square pixels (0 when disjoint).</summary>
    Private Shared Function OverlapArea(a As Rectangle, b As Rectangle) As Long
        Dim w As Long = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)
        Dim h As Long = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top)
        If w <= 0 OrElse h <= 0 Then Return 0
        Return w * h
    End Function

    ''' <summary>True when the upper-right corner of the title strip (where the Close button sits)
    ''' lies inside at least one working area.</summary>
    Private Shared Function TitleBarRightOnAny(r As Rectangle, workAreas As IList(Of Rectangle)) As Boolean
        For Each area In workAreas
            If r.Top >= area.Top - TopFrameTolerance AndAlso
               r.Top + TitleStripHeight <= area.Bottom AndAlso
               r.Right <= area.Right AndAlso
               r.Right > area.Left Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>Squared distance between the rectangle's centre and the nearest point of the area.</summary>
    Private Shared Function DistanceSquared(area As Rectangle, r As Rectangle) As Long
        Dim cx = r.Left + r.Width \ 2
        Dim cy = r.Top + r.Height \ 2
        Dim dx As Long = 0
        If cx < area.Left Then
            dx = area.Left - cx
        ElseIf cx > area.Right Then
            dx = cx - area.Right
        End If
        Dim dy As Long = 0
        If cy < area.Top Then
            dy = area.Top - cy
        ElseIf cy > area.Bottom Then
            dy = cy - area.Bottom
        End If
        Return dx * dx + dy * dy
    End Function

    ''' <summary>The working areas of the displays attached right now.</summary>
    Friend Shared Function CurrentWorkAreas() As List(Of Rectangle)
        Dim areas As New List(Of Rectangle)()
        Try
            For Each s In Screen.AllScreens
                areas.Add(s.WorkingArea)
            Next
        Catch
            ' No display information: Place then keeps the rectangle as it is.
        End Try
        Return areas
    End Function

    ' --- remembered SIZE vs. DPI (124 UX-202) ------------------------------------------------------
    '
    ' The editor and the thumbnail panel remember their rectangle in DEVICE pixels, and the keys already
    ' hold values written that way. A window that is scaled by AutoScaleMode.Dpi multiplies whatever size
    ' it has at its first layout, so restoring "1100 wide" on a 125 % display and letting it scale gave
    ' 1375 - and 1719 after the next close and open: the window grew every session. The rule that stops
    ' it, in three parts:
    '   1. the size is remembered together with the DPI it was measured at (written next to it);
    '   2. it is applied only AFTER the window has scaled itself (OnLoad, after PerformAutoScale; a window
    '      that is shown again applies it from its prepare step, when scaling is long done);
    '   3. a size written by a build that did not record the DPI is device pixels at the DPI the window has
    '      now, so the first run after the update restores exactly what the user left.
    ' The position stays raw: a scaled screen coordinate means nothing on a multi-monitor desktop.

    ''' <summary>The smallest and largest DPI a remembered value may claim; outside that it is noise.</summary>
    Private Const MinPlausibleDpi As Integer = 72
    Private Const MaxPlausibleDpi As Integer = 960

    ''' <summary>The DPI a size was measured at, as read back from the registry: 0 for "not recorded" (a build
    ''' before the rule, a deleted value) and for anything that is not a plausible DPI.</summary>
    Friend Shared Function ParseDpi(value As String) As Integer
        Dim dpi As Integer
        If Integer.TryParse(If(value, "").Trim(), dpi) AndAlso dpi >= MinPlausibleDpi AndAlso dpi <= MaxPlausibleDpi Then Return dpi
        Return 0
    End Function

    ''' <summary>
    ''' A remembered size in device pixels, as it has to be applied to a window whose DPI is
    ''' <paramref name="targetDpi"/>. Measured at <paramref name="savedDpi"/> it keeps its LOGICAL size, so a window
    ''' left at 1100 px on a 120-dpi display is 1467 px on a 160-dpi one. An unrecorded DPI (0) means the size
    ''' already is in the target's pixels and comes back unchanged - the rule that keeps an upgrade from resizing
    ''' anything. The result is never smaller than 1 px on a side.
    ''' </summary>
    Friend Shared Function SizeForDpi(width As Integer, height As Integer, savedDpi As Integer, targetDpi As Integer) As Size
        If savedDpi <= 0 OrElse targetDpi <= 0 OrElse savedDpi = targetDpi Then Return New Size(width, height)
        Dim factor As Double = targetDpi / CDbl(savedDpi)
        Return New Size(Math.Max(1, CInt(Math.Round(width * factor))), Math.Max(1, CInt(Math.Round(height * factor))))
    End Function

    ''' <summary>A registry value read back as a state, with anything unknown as normal.</summary>
    Friend Shared Function ParseState(value As String) As String
        Select Case If(value, "").Trim().ToLowerInvariant()
            Case StateMaximized : Return StateMaximized
            Case StateFullScreen : Return StateFullScreen
            Case Else : Return StateNormal
        End Select
    End Function

End Class
#End If
