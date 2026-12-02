Imports System.Windows

Namespace Dialogs

    ''' <summary>Pure geometry for D9 floating notices (toasts, consent strips, on-top chips).</summary>
    Friend NotInheritable Class NoticePlacement

        Private Sub New()
        End Sub

        ''' <summary>Rectangles of the stacked toasts and consent strips: the first size at the bottom reading-end
        ''' corner of the working area, margin away from the edges, subsequent ones above it, gap apart.</summary>
        Friend Shared Function Stack(workArea As Rect, sizes As IReadOnlyList(Of Size),
                                     rightToLeft As Boolean, gap As Double, margin As Double) As Rect()
            If sizes Is Nothing OrElse sizes.Count = 0 Then Return Array.Empty(Of Rect)()
            Dim result(sizes.Count - 1) As Rect
            Dim bottom As Double = workArea.Bottom - margin
            For i As Integer = 0 To sizes.Count - 1
                Dim sz = sizes(i)
                Dim y As Double = bottom - sz.Height
                Dim x As Double = If(rightToLeft, workArea.Left + margin, workArea.Right - margin - sz.Width)
                result(i) = New Rect(x, y, sz.Width, sz.Height)
                bottom = y - gap
            Next
            Return result
        End Function

        ''' <summary>The default place of a chip: the top reading-end corner of the working area, margin away.</summary>
        Friend Shared Function ChipDefault(workArea As Rect, size As Size,
                                           rightToLeft As Boolean, margin As Double) As Rect
            Dim x As Double = If(rightToLeft, workArea.Left + margin, workArea.Right - margin - size.Width)
            Dim y As Double = workArea.Top + margin
            Return New Rect(x, y, size.Width, size.Height)
        End Function

        ''' <summary>The widest an anchored notice gets over an anchor of this width: the anchor less a side margin of
        ''' 24 each way, held between 160 and 560, and never wider than the anchor itself. In units; factor is the
        ''' metric factor.</summary>
        Friend Shared Function AnchoredWidthLimit(anchorWidth As Double, factor As Double) As Double
            Dim wanted As Double = Math.Max(160.0 * factor, Math.Min(560.0 * factor, anchorWidth - 48.0 * factor))
            Return Math.Max(0.0, Math.Min(wanted, anchorWidth))
        End Function

        ''' <summary>Where an anchored notice sits: centred across the anchor, its bottom edge bottomMargin above the
        ''' anchor's bottom, and never outside the anchor - a notice larger than the anchor is cut to it. Any one unit
        ''' for all three arguments (the caller gives device pixels).</summary>
        Friend Shared Function OverAnchor(anchor As Rect, size As Size, bottomMargin As Double) As Rect
            Dim w As Double = Math.Min(size.Width, anchor.Width)
            Dim h As Double = Math.Min(size.Height, anchor.Height)
            Dim x As Double = anchor.Left + Math.Floor((anchor.Width - w) / 2.0)
            Dim y As Double = Math.Max(anchor.Top, anchor.Bottom - bottomMargin - h)
            Return New Rect(x, y, w, h)
        End Function

        ''' <summary>A stored rectangle moved back inside the nearest working area.</summary>
        Friend Shared Function Clamp(stored As Rect, workAreas As IReadOnlyList(Of Rect)) As Rect
            If workAreas Is Nothing OrElse workAreas.Count = 0 Then Return stored

            Dim cx As Double = stored.Left + stored.Width * 0.5
            Dim cy As Double = stored.Top + stored.Height * 0.5
            Dim nearest As Rect = workAreas(0)
            Dim bestDist As Double = Double.MaxValue

            For Each area As Rect In workAreas
                Dim px As Double = Math.Max(area.Left, Math.Min(cx, area.Right))
                Dim py As Double = Math.Max(area.Top, Math.Min(cy, area.Bottom))
                Dim dx As Double = cx - px
                Dim dy As Double = cy - py
                Dim dist As Double = dx * dx + dy * dy
                If dist < bestDist Then
                    bestDist = dist
                    nearest = area
                End If
            Next

            Dim w As Double = Math.Min(stored.Width, nearest.Width)
            Dim h As Double = Math.Min(stored.Height, nearest.Height)
            Dim maxLeft As Double = Math.Max(nearest.Left, nearest.Right - w)
            Dim maxTop As Double = Math.Max(nearest.Top, nearest.Bottom - h)
            Dim x As Double = Math.Max(nearest.Left, Math.Min(stored.Left, maxLeft))
            Dim y As Double = Math.Max(nearest.Top, Math.Min(stored.Top, maxTop))
            Return New Rect(x, y, w, h)
        End Function

    End Class

End Namespace
