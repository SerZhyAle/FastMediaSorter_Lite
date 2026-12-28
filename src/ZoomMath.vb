#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing

' The geometry behind the classic zoom model - modern build only, like the rest of
' the feature (012_SPECIFICATION_ZOOM_PAN_CLASSIC_DOTNET10.md), so this whole file
' compiles to nothing in the x86 viewer.
'
' WHY IT IS SEPARATE FROM Main_Form.Zoom.vb: everything here is a pure function of
' its arguments - no control state, no side effects. That is what lets the rules
' (fit / clamp / snap / step / anchor) be proven in tests instead of by eye, and it
' keeps the form partial down to the WinForms glue that reads panel_Media and moves
' the boxes.
Friend Module ZoomMath

    ' --- tuning (spec 4.1, defaults O-Z-6 / O-Z-7) ---
    Friend Const Step_Normal As Double = 1.25       ' one wheel notch / NumPad +-
    Friend Const Step_Fast As Double = 1.5          ' Ctrl + wheel
    Friend Const Factor_Max As Double = 40.0        ' 4000 %
    Friend Const Factor_Floor As Double = 0.05      ' 5 %, unless Fit is smaller
    Friend Const Snap_Tolerance As Double = 0.03    ' +-3 % pull onto Fit / 100 %
    Friend Const Keep_Visible_Px As Integer = 100   ' grabbable strip left on screen

    ''' <summary>Fixed percentage choices offered by the toolbar zoom scale picker.</summary>
    Friend ReadOnly ScalePresetsPercent As Integer() = {25, 50, 75, 100, 150, 200, 300, 400, 800}

    ''' <summary>Whether a scale-picker preset matches the live zoom state (Fit never checks a numeric preset).</summary>
    Friend Function IsPresetActive(zoomModeFree As Boolean, currentFactor As Double, presetPercent As Integer) As Boolean
        Return zoomModeFree AndAlso CInt(Math.Round(currentFactor * 100.0)) = presetPercent
    End Function

    ''' <summary>
    ''' Scale the image gets at Fit: it is letterboxed inside the panel, so the smaller
    ''' of the two ratios wins. This is what "Fit" means numerically.
    ''' </summary>
    Friend Function FitFactor(imageWidth As Integer, imageHeight As Integer,
                              panelWidth As Integer, panelHeight As Integer) As Double
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse panelWidth <= 0 OrElse panelHeight <= 0 Then Return 1.0
        Return Math.Min(panelWidth / CDbl(imageWidth), panelHeight / CDbl(imageHeight))
    End Function

    ''' <summary>
    ''' Never force the user above 4000 %, and never below 5 % - except when Fit itself
    ''' is smaller than 5 % (a huge image in a small window), where Fit is the honest
    ''' floor: refusing to show the whole picture would be the bug, not the limit.
    ''' The ceiling mirrors it: a tiny image whose Fit is above 4000 % has Fit as its
    ''' ceiling, or "zoom in" would shrink it (audit B-09).
    ''' </summary>
    Friend Function Clamp(value As Double, fitFactor As Double) As Double
        Dim lower As Double = Math.Min(Factor_Floor, fitFactor)
        Dim upper As Double = Math.Max(Factor_Max, fitFactor)
        Return Math.Max(lower, Math.Min(upper, value))
    End Function

    ''' <summary>
    ''' Pull a nearly-Fit / nearly-100 % scale exactly onto that anchor, so stepping
    ''' past them actually lands on them (spec 4.1, O-Z-6). Fit uses a relative
    ''' tolerance because Fit itself can be any scale; at 100 % the two coincide.
    ''' </summary>
    Friend Function Snap(value As Double, fitFactor As Double) As Double
        If fitFactor > 0 AndAlso Math.Abs(value - fitFactor) / fitFactor <= Snap_Tolerance Then Return fitFactor
        If Math.Abs(value - 1.0) <= Snap_Tolerance Then Return 1.0
        Return value
    End Function

    ''' <summary>One notch from the current scale. In and out are exact inverses, so a
    ''' wheel down after a wheel up returns to where you were.</summary>
    Friend Function StepFrom(current As Double, zoomIn As Boolean, fast As Boolean) As Double
        Dim multiplier As Double = If(fast, Step_Fast, Step_Normal)
        Return If(zoomIn, current * multiplier, current / multiplier)
    End Function

    ''' <summary>
    ''' Where the anchor sits inside the displayed image, as a 0..1 fraction of it.
    ''' An anchor outside the image (the cursor is on a perspective bar) has no
    ''' meaningful fraction - zoom about the image centre instead of flinging it away.
    ''' </summary>
    Friend Function AnchorFraction(anchorOnPanel As Point, shown As Rectangle) As PointF
        If shown.Width <= 0 OrElse shown.Height <= 0 Then Return New PointF(0.5F, 0.5F)

        Dim relX As Double = (anchorOnPanel.X - shown.X) / CDbl(shown.Width)
        Dim relY As Double = (anchorOnPanel.Y - shown.Y) / CDbl(shown.Height)
        If relX < 0 OrElse relX > 1 Then relX = 0.5
        If relY < 0 OrElse relY > 1 Then relY = 0.5
        Return New PointF(CSng(relX), CSng(relY))
    End Function

    ''' <summary>
    ''' Не даёт увести бокс целиком за пределы панели: те же 100 px, что
    ''' гарантирует AnchoredBounds - одно правило на шаг зума и на drag.
    ''' </summary>
    Friend Function ClampPan(location As Point, boxSize As Size, panelSize As Size) As Point
        ' The strip can never exceed the box itself: an image zoomed down to a handful
        ' of pixels would otherwise be shoved away from the panel edge to satisfy a
        ' 100 px promise it is too small to keep.
        Dim keepX As Integer = Math.Min(Keep_Visible_Px, boxSize.Width)
        Dim keepY As Integer = Math.Min(Keep_Visible_Px, boxSize.Height)
        Dim clampedX As Integer = Math.Max(Math.Min(location.X, panelSize.Width - keepX), -boxSize.Width + keepX)
        Dim clampedY As Integer = Math.Max(Math.Min(location.Y, panelSize.Height - keepY), -boxSize.Height + keepY)
        Return New Point(clampedX, clampedY)
    End Function

    ''' <summary>
    ''' The box the image gets at <paramref name="factor"/>, placed so the pixel under
    ''' <paramref name="anchorOnPanel"/> does not move - the whole point of zooming at
    ''' the cursor. Then nudged so a grabbable strip stays on screen (a large image can
    ''' otherwise be panned entirely out of the panel and become unreachable).
    ''' </summary>
    Friend Function AnchoredBounds(imageWidth As Integer, imageHeight As Integer, factor As Double,
                                   anchorOnPanel As Point, fraction As PointF, panelSize As Size) As Rectangle
        Dim newWidth As Integer = Math.Max(1, CInt(Math.Round(imageWidth * factor)))
        Dim newHeight As Integer = Math.Max(1, CInt(Math.Round(imageHeight * factor)))

        Dim newLeft As Integer = CInt(Math.Round(anchorOnPanel.X - fraction.X * newWidth))
        Dim newTop As Integer = CInt(Math.Round(anchorOnPanel.Y - fraction.Y * newHeight))

        Dim clamped As Point = ClampPan(New Point(newLeft, newTop), New Size(newWidth, newHeight), panelSize)

        Return New Rectangle(clamped.X, clamped.Y, newWidth, newHeight)
    End Function

    ''' <summary>
    ''' The rectangle the WHOLE image occupies on the panel at Fit without enlarging past
    ''' 100 % (used for PDF thumbnails). For the rectangle PictureBox.SizeMode = Zoom
    ''' actually paints (including enlarging small images), use
    ''' <see cref="PictureBoxZoomBounds"/>.
    ''' </summary>
    Friend Function FitBounds(imageWidth As Integer, imageHeight As Integer, panelSize As Size) As Rectangle
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse panelSize.Width <= 0 OrElse panelSize.Height <= 0 Then
            Return Rectangle.Empty
        End If

        Dim scale As Double = Math.Min(1.0R, Math.Min(panelSize.Width / CDbl(imageWidth), panelSize.Height / CDbl(imageHeight)))
        Dim width As Integer = Math.Max(1, Math.Min(panelSize.Width, CInt(Math.Round(imageWidth * scale))))
        Dim height As Integer = Math.Max(1, Math.Min(panelSize.Height, CInt(Math.Round(imageHeight * scale))))

        Return New Rectangle((panelSize.Width - width) \ 2, (panelSize.Height - height) \ 2, width, height)
    End Function

    ''' <summary>
    ''' The rectangle PictureBoxSizeMode.Zoom actually paints. Unlike
    ''' <see cref="FitBounds"/>, PictureBox also enlarges images smaller than its client
    ''' area. The displayed image rectangle (OCR overlay, zoom anchor, PDF viewport) and
    ''' the perspective background all use these bounds.
    ''' </summary>
    Friend Function PictureBoxZoomBounds(imageWidth As Integer, imageHeight As Integer, boxSize As Size) As Rectangle
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse boxSize.Width <= 0 OrElse boxSize.Height <= 0 Then
            Return Rectangle.Empty
        End If

        Dim scale As Double = Math.Min(boxSize.Width / CDbl(imageWidth), boxSize.Height / CDbl(imageHeight))
        Dim width As Integer = Math.Max(1, Math.Min(boxSize.Width, CInt(Math.Round(imageWidth * scale))))
        Dim height As Integer = Math.Max(1, Math.Min(boxSize.Height, CInt(Math.Round(imageHeight * scale))))
        Return New Rectangle((boxSize.Width - width) \ 2, (boxSize.Height - height) \ 2, width, height)
    End Function

    ''' <summary>
    ''' Shrinks <paramref name="area"/> vertically by the room taken by pinned, anchored top and
    ''' bottom floating panels (FMSWIN-1130). Negative insets are ignored; when the combined insets
    ''' leave less than 1 px of height, the unshrunk <paramref name="area"/> is returned so the
    ''' picture never collapses to nothing.
    ''' </summary>
    Friend Function FitViewportWithPinnedInsets(area As Rectangle, topInset As Integer, bottomInset As Integer) As Rectangle
        If area.Width <= 0 OrElse area.Height <= 0 Then Return area
        Dim safeTop As Integer = Math.Max(0, topInset)
        Dim safeBottom As Integer = Math.Max(0, bottomInset)
        If safeTop = 0 AndAlso safeBottom = 0 Then Return area
        Dim remainingHeight As Integer = area.Height - safeTop - safeBottom
        If remainingHeight <= 0 Then Return area
        Return New Rectangle(area.X, area.Y + safeTop, area.Width, remainingHeight)
    End Function

    ''' <summary>
    ''' The paint pair for the viewport (spec 012 §5): which part of the native image
    ''' (<paramref name="srcRect"/>) is visible through the panel, drawn into which part
    ''' of the panel (<paramref name="destRect"/>). <paramref name="imageBounds"/> is the
    ''' rectangle the WHOLE image occupies in panel coordinates - larger than the panel
    ''' while zoomed, letterboxed inside it at Fit. Both come back Empty when nothing
    ''' would be drawn, which doubles as the "no viewport" signal to the picture box.
    ''' </summary>
    Friend Sub ComputeViewport(imageBounds As Rectangle, imageWidth As Integer, imageHeight As Integer,
                               panelSize As Size, ByRef destRect As Rectangle, ByRef srcRect As Rectangle)
        destRect = Rectangle.Empty
        srcRect = Rectangle.Empty
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse panelSize.Width <= 0 OrElse panelSize.Height <= 0 OrElse
           imageBounds.Width <= 0 OrElse imageBounds.Height <= 0 Then Return

        ' Round the visible source strip OUTWARD, then derive the destination back from
        ' the clamped strip: clipping one rect without the other would stretch the image.
        Dim scaleX As Double = imageWidth / CDbl(imageBounds.Width)
        Dim scaleY As Double = imageHeight / CDbl(imageBounds.Height)

        Dim srcLeft As Integer = Math.Max(0, Math.Min(imageWidth, CInt(Math.Floor(-imageBounds.X * scaleX))))
        Dim srcTop As Integer = Math.Max(0, Math.Min(imageHeight, CInt(Math.Floor(-imageBounds.Y * scaleY))))
        Dim srcRight As Integer = Math.Max(0, Math.Min(imageWidth, CInt(Math.Ceiling((panelSize.Width - imageBounds.X) * scaleX))))
        Dim srcBottom As Integer = Math.Max(0, Math.Min(imageHeight, CInt(Math.Ceiling((panelSize.Height - imageBounds.Y) * scaleY))))
        If srcRight <= srcLeft OrElse srcBottom <= srcTop Then Return

        Dim invX As Double = imageBounds.Width / CDbl(imageWidth)
        Dim invY As Double = imageBounds.Height / CDbl(imageHeight)
        Dim dest As New Rectangle(CInt(Math.Floor(imageBounds.X + srcLeft * invX)),
                                  CInt(Math.Floor(imageBounds.Y + srcTop * invY)),
                                  CInt(Math.Ceiling((srcRight - srcLeft) * invX)),
                                  CInt(Math.Ceiling((srcBottom - srcTop) * invY)))

        destRect = Rectangle.Intersect(dest, New Rectangle(Point.Empty, panelSize))
        If destRect.Width <= 0 OrElse destRect.Height <= 0 Then
            destRect = Rectangle.Empty
            Return
        End If
        srcRect = New Rectangle(srcLeft, srcTop, srcRight - srcLeft, srcBottom - srcTop)
    End Sub

End Module
#End If
