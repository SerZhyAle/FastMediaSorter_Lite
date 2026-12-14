#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing

''' <summary>Model for the side-by-side photo comparison window (FMSWIN-0823):
''' tracks per-side viewport sizes, zoom/pan state, zoom linking, and keyboard/pointer actions.</summary>
Friend NotInheritable Class PhotoCompareModel

    Private _document As PhotoCompareDocument
    Private _ownsProbeDocument As Boolean
    Private _leftState As ComparePaneState = ComparePaneState.Fit
    Private _rightState As ComparePaneState = ComparePaneState.Fit
    Private _linkZoom As Boolean = True
    Private _lastInteractedLeft As Boolean = True
    Private _leftViewport As New Size(800, 600)
    Private _rightViewport As New Size(800, 600)

    Friend Sub New(document As PhotoCompareDocument)
        If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
        _document = document
    End Sub

    Friend Event StateChanged As EventHandler
    Friend Event ViewportChanged As EventHandler
    Friend Event DocumentChanged As EventHandler

    Friend ReadOnly Property Document As PhotoCompareDocument
        Get
            Return _document
        End Get
    End Property

    Friend ReadOnly Property LinkZoom As Boolean
        Get
            Return _linkZoom
        End Get
    End Property

    Friend Function SideOf(isLeft As Boolean) As PhotoCompareSide
        Return If(isLeft, _document.Left, _document.Right)
    End Function

    Friend Function StateOf(isLeft As Boolean) As ComparePaneState
        Return If(isLeft, _leftState, _rightState)
    End Function

    Friend Function ViewportOf(isLeft As Boolean) As Size
        Return If(isLeft, _leftViewport, _rightViewport)
    End Function

    Friend Sub SetViewportSize(isLeft As Boolean, width As Double, height As Double)
        Dim w As Integer = Math.Max(1, CInt(Math.Round(width)))
        Dim h As Integer = Math.Max(1, CInt(Math.Round(height)))
        Dim nextSize As New Size(w, h)
        Dim current As Size = ViewportOf(isLeft)
        If current = nextSize Then Return
        If isLeft Then
            _leftViewport = nextSize
            If _document.Left.IsLoaded Then
                _leftState = PhotoCompareMath.ClampState(_leftState, _document.Left.PixelWidth, _document.Left.PixelHeight, w, h)
            End If
        Else
            _rightViewport = nextSize
            If _document.Right.IsLoaded Then
                _rightState = PhotoCompareMath.ClampState(_rightState, _document.Right.PixelWidth, _document.Right.PixelHeight, w, h)
            End If
        End If
        RaiseEvent ViewportChanged(Me, EventArgs.Empty)
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub SetLinkZoom(linked As Boolean)
        If _linkZoom = linked Then Return
        _linkZoom = linked
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub ToggleLinkZoom()
        SetLinkZoom(Not _linkZoom)
    End Sub

    Friend Function CanResetZoom() As Boolean
        Dim leftMoved As Boolean = _document.Left.IsLoaded AndAlso Not _leftState.IsAtFit
        Dim rightMoved As Boolean = _document.Right.IsLoaded AndAlso Not _rightState.IsAtFit
        Return leftMoved OrElse rightMoved
    End Function

    Friend Function ResetDisabledReason() As String
        If CanResetZoom() Then Return Nothing
        Return Localization.T("Обе фотографии уже вписаны в окно")
    End Function

    Friend Sub ResetZoom()
        Dim changed As Boolean = Not _leftState.IsAtFit OrElse Not _rightState.IsAtFit
        _leftState = ComparePaneState.Fit
        _rightState = ComparePaneState.Fit
        If changed Then
            RaiseEvent ViewportChanged(Me, EventArgs.Empty)
            RaiseEvent StateChanged(Me, EventArgs.Empty)
        End If
    End Sub

    Friend Sub ResetSideOrLinked(isLeft As Boolean)
        If _linkZoom Then
            ResetZoom()
            Return
        End If
        _lastInteractedLeft = isLeft
        If isLeft Then
            If _leftState.IsAtFit Then Return
            _leftState = ComparePaneState.Fit
        Else
            If _rightState.IsAtFit Then Return
            _rightState = ComparePaneState.Fit
        End If
        RaiseEvent ViewportChanged(Me, EventArgs.Empty)
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub ZoomAt(isLeft As Boolean, anchorX As Double, anchorY As Double, zoomIn As Boolean, fast As Boolean)
        Dim multiplier As Double = If(fast, PhotoCompareMath.Step_Fast, PhotoCompareMath.Step_Normal)
        Dim ratio As Double = If(zoomIn, multiplier, 1.0 / multiplier)
        ZoomRatioAt(isLeft, anchorX, anchorY, ratio)
    End Sub

    Friend Sub ZoomStep(zoomIn As Boolean, fast As Boolean)
        Dim targetLeft As Boolean = If(_document.Left.IsLoaded AndAlso _document.Right.IsLoaded, _lastInteractedLeft, _document.Left.IsLoaded)
        Dim vp As Size = ViewportOf(targetLeft)
        ZoomAt(targetLeft, vp.Width * 0.5, vp.Height * 0.5, zoomIn, fast)
    End Sub

    Friend Sub ZoomRatioAt(isLeft As Boolean, anchorX As Double, anchorY As Double, zoomRatio As Double)
        Dim primary As PhotoCompareSide = SideOf(isLeft)
        If Not primary.IsLoaded Then Return
        _lastInteractedLeft = isLeft

        Dim primaryVp As Size = ViewportOf(isLeft)
        Dim beforePrimary As ComparePaneState = StateOf(isLeft)
        Dim nextPrimary As ComparePaneState = PhotoCompareMath.ZoomAtPointWithRatio(
            beforePrimary, primary.PixelWidth, primary.PixelHeight,
            primaryVp.Width, primaryVp.Height, anchorX, anchorY, zoomRatio)

        If isLeft Then
            _leftState = nextPrimary
        Else
            _rightState = nextPrimary
        End If

        If _linkZoom Then
            Dim companionLeft As Boolean = Not isLeft
            Dim companion As PhotoCompareSide = SideOf(companionLeft)
            If companion.IsLoaded Then
                Dim companionVp As Size = ViewportOf(companionLeft)
                Dim primaryBounds As CompareRect = PhotoCompareMath.DisplayedBounds(
                    beforePrimary, primary.PixelWidth, primary.PixelHeight, primaryVp.Width, primaryVp.Height)
                Dim companionBounds As CompareRect = PhotoCompareMath.DisplayedBounds(
                    StateOf(companionLeft), companion.PixelWidth, companion.PixelHeight, companionVp.Width, companionVp.Height)

                Dim compAnchorX As Double = companionVp.Width * 0.5
                Dim compAnchorY As Double = companionVp.Height * 0.5
                If Not primaryBounds.IsEmpty AndAlso Not companionBounds.IsEmpty Then
                    Dim relX As Double = (anchorX - primaryBounds.X) / primaryBounds.Width
                    Dim relY As Double = (anchorY - primaryBounds.Y) / primaryBounds.Height
                    If relX >= 0.0 AndAlso relX <= 1.0 AndAlso relY >= 0.0 AndAlso relY <= 1.0 Then
                        compAnchorX = companionBounds.X + relX * companionBounds.Width
                        compAnchorY = companionBounds.Y + relY * companionBounds.Height
                    End If
                End If

                Dim effectiveRatio As Double = If(beforePrimary.RelativeZoom > 0.0,
                                                  nextPrimary.RelativeZoom / beforePrimary.RelativeZoom, zoomRatio)
                Dim nextCompanion As ComparePaneState = PhotoCompareMath.ZoomAtPointWithRatio(
                    StateOf(companionLeft), companion.PixelWidth, companion.PixelHeight,
                    companionVp.Width, companionVp.Height, compAnchorX, compAnchorY, effectiveRatio)
                If companionLeft Then
                    _leftState = nextCompanion
                Else
                    _rightState = nextCompanion
                End If
            End If
        End If

        RaiseEvent ViewportChanged(Me, EventArgs.Empty)
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub Pan(isLeft As Boolean, deltaX As Double, deltaY As Double)
        Dim primary As PhotoCompareSide = SideOf(isLeft)
        If Not primary.IsLoaded Then Return
        _lastInteractedLeft = isLeft

        Dim primaryVp As Size = ViewportOf(isLeft)
        Dim normDx As Double = 0.0
        Dim normDy As Double = 0.0
        Dim nextPrimary As ComparePaneState = PhotoCompareMath.PanByDelta(
            StateOf(isLeft), primary.PixelWidth, primary.PixelHeight,
            primaryVp.Width, primaryVp.Height, deltaX, deltaY, normDx, normDy)

        If isLeft Then
            _leftState = nextPrimary
        Else
            _rightState = nextPrimary
        End If

        If _linkZoom Then
            Dim companionLeft As Boolean = Not isLeft
            Dim companion As PhotoCompareSide = SideOf(companionLeft)
            If companion.IsLoaded Then
                Dim companionVp As Size = ViewportOf(companionLeft)
                Dim nextCompanion As ComparePaneState = PhotoCompareMath.PanByFraction(
                    StateOf(companionLeft), companion.PixelWidth, companion.PixelHeight,
                    companionVp.Width, companionVp.Height, normDx, normDy)
                If companionLeft Then
                    _leftState = nextCompanion
                Else
                    _rightState = nextCompanion
                End If
            End If
        End If

        RaiseEvent ViewportChanged(Me, EventArgs.Empty)
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Function StatusText() As String
        Dim leftOk As Boolean = _document.Left.IsLoaded
        Dim rightOk As Boolean = _document.Right.IsLoaded
        If leftOk AndAlso rightOk Then
            Dim pctL As Integer = PhotoCompareMath.DisplayPercent(_leftState.RelativeZoom, _document.Left.PixelWidth, _document.Left.PixelHeight, _leftViewport.Width, _leftViewport.Height)
            Dim pctR As Integer = PhotoCompareMath.DisplayPercent(_rightState.RelativeZoom, _document.Right.PixelWidth, _document.Right.PixelHeight, _rightViewport.Width, _rightViewport.Height)
            If _linkZoom Then
                Return Localization.TF("Масштаб: {0}% | {1}% (связан)", pctL, pctR)
            End If
            Return Localization.TF("Масштаб: {0}% | {1}% (независимо)", pctL, pctR)
        End If
        If leftOk Then
            Dim pctL As Integer = PhotoCompareMath.DisplayPercent(_leftState.RelativeZoom, _document.Left.PixelWidth, _document.Left.PixelHeight, _leftViewport.Width, _leftViewport.Height)
            Return Localization.TF("Масштаб: {0}%", pctL)
        End If
        If rightOk Then
            Dim pctR As Integer = PhotoCompareMath.DisplayPercent(_rightState.RelativeZoom, _document.Right.PixelWidth, _document.Right.PixelHeight, _rightViewport.Width, _rightViewport.Height)
            Return Localization.TF("Масштаб: {0}%", pctR)
        End If
        Return ""
    End Function

    Friend Sub ApplyProbeScene(state As String)
        Dim mode As String = If(state, "default")
        If String.Equals(mode, "one-missing", StringComparison.Ordinal) Then
            SwapProbeDocument(PhotoCompareDocument.Probe("one-missing"))
            _linkZoom = True
        ElseIf String.Equals(mode, "unlinked", StringComparison.Ordinal) Then
            SwapProbeDocument(PhotoCompareDocument.Probe("default"))
            _linkZoom = False
            _leftState = New ComparePaneState(2.0, 0.35, 0.35)
            _rightState = ComparePaneState.Fit
        Else
            SwapProbeDocument(PhotoCompareDocument.Probe("default"))
            _linkZoom = True
            _leftState = ComparePaneState.Fit
            _rightState = ComparePaneState.Fit
        End If
        RaiseEvent DocumentChanged(Me, EventArgs.Empty)
        RaiseEvent ViewportChanged(Me, EventArgs.Empty)
        RaiseEvent StateChanged(Me, EventArgs.Empty)
    End Sub

    Friend Sub ReleaseProbeDocumentIfOwned()
        If _ownsProbeDocument Then
            _ownsProbeDocument = False
            _document?.Dispose()
        End If
    End Sub

    Private Sub SwapProbeDocument(nextDoc As PhotoCompareDocument)
        If _ownsProbeDocument AndAlso _document IsNot Nothing Then
            _document.Dispose()
        End If
        _document = nextDoc
        _ownsProbeDocument = True
        _leftState = ComparePaneState.Fit
        _rightState = ComparePaneState.Fit
    End Sub

End Class
#End If
