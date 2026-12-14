#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing

Friend Structure CompareRect

    Friend Shared ReadOnly Empty As New CompareRect(0.0, 0.0, 0.0, 0.0)

    Friend Sub New(x As Double, y As Double, width As Double, height As Double)
        Me.X = x
        Me.Y = y
        Me.Width = width
        Me.Height = height
    End Sub

    Friend ReadOnly Property X As Double
    Friend ReadOnly Property Y As Double
    Friend ReadOnly Property Width As Double
    Friend ReadOnly Property Height As Double

    Friend ReadOnly Property IsEmpty As Boolean
        Get
            Return Width <= 0.0 OrElse Height <= 0.0
        End Get
    End Property

End Structure

Friend Structure ComparePaneState

    Friend Shared ReadOnly Fit As New ComparePaneState(1.0, 0.5, 0.5)

    Friend Sub New(relativeZoom As Double, centerX As Double, centerY As Double)
        Me.RelativeZoom = relativeZoom
        Me.CenterX = centerX
        Me.CenterY = centerY
    End Sub

    Friend ReadOnly Property RelativeZoom As Double
    Friend ReadOnly Property CenterX As Double
    Friend ReadOnly Property CenterY As Double

    Friend ReadOnly Property IsAtFit As Boolean
        Get
            Return RelativeZoom <= PhotoCompareMath.Min_Relative_Zoom + 0.0001
        End Get
    End Property

End Structure

''' <summary>Pure geometry for side-by-side comparison panes (FMSWIN-0823):
''' relative-to-fit zoom, normalized center coordinates for cross-aspect-ratio linking,
''' pan clamping, cursor-anchored zooming, and O(1) visible-strip viewport projection.</summary>
Friend Module PhotoCompareMath

    Friend Const Min_Relative_Zoom As Double = 1.0
    Friend Const Max_Relative_Zoom As Double = 20.0
    Friend Const Step_Normal As Double = 1.25
    Friend Const Step_Fast As Double = 1.5
    Friend Const Snap_Fit_Tolerance As Double = 0.03

    Friend Function FitScale(imageWidth As Integer, imageHeight As Integer,
                             viewportWidth As Double, viewportHeight As Double) As Double
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse viewportWidth <= 0.0 OrElse viewportHeight <= 0.0 Then
            Return 1.0
        End If
        Return Math.Min(viewportWidth / CDbl(imageWidth), viewportHeight / CDbl(imageHeight))
    End Function

    Friend Function ClampZoom(relativeZoom As Double) As Double
        If Double.IsNaN(relativeZoom) OrElse Double.IsInfinity(relativeZoom) Then Return Min_Relative_Zoom
        Dim clamped As Double = Math.Max(Min_Relative_Zoom, Math.Min(Max_Relative_Zoom, relativeZoom))
        If Math.Abs(clamped - Min_Relative_Zoom) <= Snap_Fit_Tolerance Then Return Min_Relative_Zoom
        Return clamped
    End Function

    Friend Function ClampState(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                               viewportWidth As Double, viewportHeight As Double) As ComparePaneState
        Dim zoom As Double = ClampZoom(state.RelativeZoom)
        If zoom <= Min_Relative_Zoom + 0.0001 Then Return ComparePaneState.Fit

        Dim baseFit As Double = FitScale(imageWidth, imageHeight, viewportWidth, viewportHeight)
        Dim dispW As Double = imageWidth * baseFit * zoom
        Dim dispH As Double = imageHeight * baseFit * zoom
        If dispW <= 0.0 OrElse dispH <= 0.0 OrElse viewportWidth <= 0.0 OrElse viewportHeight <= 0.0 Then
            Return New ComparePaneState(zoom, 0.5, 0.5)
        End If

        Dim cx As Double = If(Double.IsNaN(state.CenterX) OrElse Double.IsInfinity(state.CenterX), 0.5, state.CenterX)
        Dim cy As Double = If(Double.IsNaN(state.CenterY) OrElse Double.IsInfinity(state.CenterY), 0.5, state.CenterY)

        If dispW <= viewportWidth + 0.5 Then
            cx = 0.5
        Else
            Dim halfSpanX As Double = 0.5 * viewportWidth / dispW
            cx = Math.Max(halfSpanX, Math.Min(1.0 - halfSpanX, cx))
        End If

        If dispH <= viewportHeight + 0.5 Then
            cy = 0.5
        Else
            Dim halfSpanY As Double = 0.5 * viewportHeight / dispH
            cy = Math.Max(halfSpanY, Math.Min(1.0 - halfSpanY, cy))
        End If

        Return New ComparePaneState(zoom, cx, cy)
    End Function

    Friend Function DisplayedBounds(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                                    viewportWidth As Double, viewportHeight As Double) As CompareRect
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse viewportWidth <= 0.0 OrElse viewportHeight <= 0.0 Then
            Return CompareRect.Empty
        End If

        Dim clamped As ComparePaneState = ClampState(state, imageWidth, imageHeight, viewportWidth, viewportHeight)
        Dim scale As Double = FitScale(imageWidth, imageHeight, viewportWidth, viewportHeight) * clamped.RelativeZoom
        Dim dispW As Double = imageWidth * scale
        Dim dispH As Double = imageHeight * scale
        Dim left As Double = (viewportWidth * 0.5) - (clamped.CenterX * dispW)
        Dim top As Double = (viewportHeight * 0.5) - (clamped.CenterY * dispH)
        Return New CompareRect(left, top, dispW, dispH)
    End Function

    Friend Function ZoomAtPointWithRatio(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                                         viewportWidth As Double, viewportHeight As Double,
                                         anchorX As Double, anchorY As Double, zoomRatio As Double) As ComparePaneState
        If imageWidth <= 0 OrElse imageHeight <= 0 OrElse viewportWidth <= 0.0 OrElse viewportHeight <= 0.0 Then
            Return ClampState(New ComparePaneState(state.RelativeZoom * zoomRatio, state.CenterX, state.CenterY),
                              imageWidth, imageHeight, viewportWidth, viewportHeight)
        End If

        Dim before As CompareStateNormalized = CaptureAnchor(state, imageWidth, imageHeight, viewportWidth, viewportHeight, anchorX, anchorY)
        Dim targetZoom As Double = ClampZoom(before.CurrentZoom * zoomRatio)
        If targetZoom <= Min_Relative_Zoom + 0.0001 Then Return ComparePaneState.Fit

        Dim baseFit As Double = FitScale(imageWidth, imageHeight, viewportWidth, viewportHeight)
        Dim newW As Double = imageWidth * baseFit * targetZoom
        Dim newH As Double = imageHeight * baseFit * targetZoom
        Dim newLeft As Double = before.EffectiveAnchorX - (before.FractionX * newW)
        Dim newTop As Double = before.EffectiveAnchorY - (before.FractionY * newH)
        Dim newCenterX As Double = ((viewportWidth * 0.5) - newLeft) / newW
        Dim newCenterY As Double = ((viewportHeight * 0.5) - newTop) / newH
        Return ClampState(New ComparePaneState(targetZoom, newCenterX, newCenterY), imageWidth, imageHeight, viewportWidth, viewportHeight)
    End Function

    Friend Function ZoomAtPoint(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                                viewportWidth As Double, viewportHeight As Double,
                                anchorX As Double, anchorY As Double, zoomIn As Boolean, fast As Boolean) As ComparePaneState
        Dim multiplier As Double = If(fast, Step_Fast, Step_Normal)
        Dim ratio As Double = If(zoomIn, multiplier, 1.0 / multiplier)
        Return ZoomAtPointWithRatio(state, imageWidth, imageHeight, viewportWidth, viewportHeight, anchorX, anchorY, ratio)
    End Function

    Friend Function PanByDelta(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                               viewportWidth As Double, viewportHeight As Double,
                               deltaX As Double, deltaY As Double,
                               ByRef normalizedDeltaX As Double, ByRef normalizedDeltaY As Double) As ComparePaneState
        normalizedDeltaX = 0.0
        normalizedDeltaY = 0.0
        Dim bounds As CompareRect = DisplayedBounds(state, imageWidth, imageHeight, viewportWidth, viewportHeight)
        If bounds.IsEmpty Then Return ClampState(state, imageWidth, imageHeight, viewportWidth, viewportHeight)

        normalizedDeltaX = -deltaX / bounds.Width
        normalizedDeltaY = -deltaY / bounds.Height
        Dim nextState As New ComparePaneState(state.RelativeZoom, state.CenterX + normalizedDeltaX, state.CenterY + normalizedDeltaY)
        Return ClampState(nextState, imageWidth, imageHeight, viewportWidth, viewportHeight)
    End Function

    Friend Function PanByFraction(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                                  viewportWidth As Double, viewportHeight As Double,
                                  deltaFracX As Double, deltaFracY As Double) As ComparePaneState
        Dim nextState As New ComparePaneState(state.RelativeZoom, state.CenterX + deltaFracX, state.CenterY + deltaFracY)
        Return ClampState(nextState, imageWidth, imageHeight, viewportWidth, viewportHeight)
    End Function

    Friend Sub ComputeViewport(bounds As CompareRect, imageWidth As Integer, imageHeight As Integer,
                               viewportWidth As Double, viewportHeight As Double,
                               ByRef destRect As CompareRect, ByRef srcPixelRect As Rectangle)
        destRect = CompareRect.Empty
        srcPixelRect = Rectangle.Empty
        If bounds.IsEmpty OrElse imageWidth <= 0 OrElse imageHeight <= 0 OrElse viewportWidth <= 0.0 OrElse viewportHeight <= 0.0 Then
            Return
        End If

        Dim scaleX As Double = imageWidth / bounds.Width
        Dim scaleY As Double = imageHeight / bounds.Height

        Dim srcLeft As Integer = Math.Max(0, Math.Min(imageWidth, CInt(Math.Floor(-bounds.X * scaleX))))
        Dim srcTop As Integer = Math.Max(0, Math.Min(imageHeight, CInt(Math.Floor(-bounds.Y * scaleY))))
        Dim srcRight As Integer = Math.Max(0, Math.Min(imageWidth, CInt(Math.Ceiling((viewportWidth - bounds.X) * scaleX))))
        Dim srcBottom As Integer = Math.Max(0, Math.Min(imageHeight, CInt(Math.Ceiling((viewportHeight - bounds.Y) * scaleY))))
        If srcRight <= srcLeft OrElse srcBottom <= srcTop Then Return

        Dim invX As Double = bounds.Width / CDbl(imageWidth)
        Dim invY As Double = bounds.Height / CDbl(imageHeight)
        Dim destLeft As Double = bounds.X + srcLeft * invX
        Dim destTop As Double = bounds.Y + srcTop * invY
        Dim destWidth As Double = (srcRight - srcLeft) * invX
        Dim destHeight As Double = (srcBottom - srcTop) * invY
        If destWidth <= 0.0 OrElse destHeight <= 0.0 Then Return

        destRect = New CompareRect(destLeft, destTop, destWidth, destHeight)
        srcPixelRect = New Rectangle(srcLeft, srcTop, srcRight - srcLeft, srcBottom - srcTop)
    End Sub

    Friend Function DisplayPercent(relativeZoom As Double, imageWidth As Integer, imageHeight As Integer,
                                   viewportWidth As Double, viewportHeight As Double) As Integer
        Dim scale As Double = FitScale(imageWidth, imageHeight, viewportWidth, viewportHeight) * ClampZoom(relativeZoom)
        Return Math.Max(1, CInt(Math.Round(scale * 100.0)))
    End Function

    Private Structure CompareStateNormalized
        Friend CurrentZoom As Double
        Friend FractionX As Double
        Friend FractionY As Double
        Friend EffectiveAnchorX As Double
        Friend EffectiveAnchorY As Double
    End Structure

    Private Function CaptureAnchor(state As ComparePaneState, imageWidth As Integer, imageHeight As Integer,
                                   viewportWidth As Double, viewportHeight As Double,
                                   anchorX As Double, anchorY As Double) As CompareStateNormalized
        Dim clamped As ComparePaneState = ClampState(state, imageWidth, imageHeight, viewportWidth, viewportHeight)
        Dim bounds As CompareRect = DisplayedBounds(clamped, imageWidth, imageHeight, viewportWidth, viewportHeight)
        Dim fracX As Double = 0.5
        Dim fracY As Double = 0.5
        Dim effX As Double = viewportWidth * 0.5
        Dim effY As Double = viewportHeight * 0.5

        If Not bounds.IsEmpty Then
            Dim relX As Double = (anchorX - bounds.X) / bounds.Width
            Dim relY As Double = (anchorY - bounds.Y) / bounds.Height
            If relX >= 0.0 AndAlso relX <= 1.0 AndAlso relY >= 0.0 AndAlso relY <= 1.0 Then
                fracX = relX
                fracY = relY
                effX = anchorX
                effY = anchorY
            Else
                fracX = clamped.CenterX
                fracY = clamped.CenterY
            End If
        End If

        Return New CompareStateNormalized With {
            .CurrentZoom = clamped.RelativeZoom,
            .FractionX = fracX,
            .FractionY = fracY,
            .EffectiveAnchorX = effX,
            .EffectiveAnchorY = effY
        }
    End Function

End Module
#End If
