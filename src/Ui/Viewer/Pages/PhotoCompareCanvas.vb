#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Host
Imports Sza.UiKit.Shell

''' <summary>WPF canvas element for one photo pane in the side-by-side comparison window (FMSWIN-0823).
''' Draws only the visible cropped strip via CroppedBitmap when zoomed, handles wheel zoom and drag pan.</summary>
Friend NotInheritable Class PhotoCompareCanvas
    Inherits FrameworkElement

    Private ReadOnly _model As PhotoCompareModel
    Private ReadOnly _isLeft As Boolean
    Private _themeHost As IKitHost
    Private _source As BitmapSource
    Private _sourceForBitmap As Bitmap
    Private _dragging As Boolean
    Private _dragLast As System.Windows.Point

    Friend Sub New(model As PhotoCompareModel, isLeft As Boolean)
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
        _model = model
        _isLeft = isLeft

        ' A picture is never mirrored in an RTL window.
        FlowDirection = System.Windows.FlowDirection.LeftToRight
        Focusable = False
        ClipToBounds = True
        UseLayoutRounding = True
        SnapsToDevicePixels = True
        Cursor = Cursors.Hand
        AutomationProperties.SetAutomationId(Me, If(isLeft, "photo-compare.canvas.left", "photo-compare.canvas.right"))
        AutomationProperties.SetName(Me, Localization.T("Сравнение фотографий"))

        AddHandler _model.ViewportChanged, AddressOf OnViewportChanged
        AddHandler _model.DocumentChanged, AddressOf OnDocumentChanged
        _themeHost = KitApp.Host
        If _themeHost IsNot Nothing Then
            AddHandler _themeHost.ThemeChanged, AddressOf OnThemeChanged
        End If
        RebuildImageSource()
    End Sub

    Friend Sub Detach()
        RemoveHandler _model.ViewportChanged, AddressOf OnViewportChanged
        RemoveHandler _model.DocumentChanged, AddressOf OnDocumentChanged
        If _themeHost IsNot Nothing Then
            RemoveHandler _themeHost.ThemeChanged, AddressOf OnThemeChanged
            _themeHost = Nothing
        End If
        _source = Nothing
        _sourceForBitmap = Nothing
    End Sub

    Friend Shared Function ToImageSource(bitmap As Bitmap) As BitmapSource
        If bitmap Is Nothing OrElse bitmap.Width <= 0 OrElse bitmap.Height <= 0 Then Return Nothing
        Dim rect As New Rectangle(0, 0, bitmap.Width, bitmap.Height)
        Dim data As BitmapData = bitmap.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
        Try
            Dim byteCount As Integer = Math.Abs(data.Stride) * data.Height
            Dim buffer(byteCount - 1) As Byte
            Marshal.Copy(data.Scan0, buffer, 0, byteCount)
            Dim src As BitmapSource = BitmapSource.Create(
                bitmap.Width, bitmap.Height, 96.0, 96.0,
                PixelFormats.Bgra32, Nothing, buffer, Math.Abs(data.Stride))
            src.Freeze()
            Return src
        Finally
            bitmap.UnlockBits(data)
        End Try
    End Function

    Protected Overrides Sub OnRenderSizeChanged(sizeInfo As SizeChangedInfo)
        MyBase.OnRenderSizeChanged(sizeInfo)
        If ActualWidth > 0.0 AndAlso ActualHeight > 0.0 Then
            _model.SetViewportSize(_isLeft, ActualWidth, ActualHeight)
        End If
        InvalidateVisual()
    End Sub

    Protected Overrides Sub OnPreviewMouseWheel(e As MouseWheelEventArgs)
        If e.Delta = 0 Then Return
        Dim side As PhotoCompareSide = _model.SideOf(_isLeft)
        If Not side.IsLoaded Then Return
        Dim pos As System.Windows.Point = e.GetPosition(Me)
        Dim fast As Boolean = (Keyboard.Modifiers And ModifierKeys.Control) = ModifierKeys.Control
        _model.ZoomAt(_isLeft, pos.X, pos.Y, e.Delta > 0, fast)
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseLeftButtonDown(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonDown(e)
        Dim side As PhotoCompareSide = _model.SideOf(_isLeft)
        If Not side.IsLoaded Then Return

        Dim pos As System.Windows.Point = e.GetPosition(Me)
        If e.ClickCount = 2 Then
            Dim current As ComparePaneState = _model.StateOf(_isLeft)
            If current.IsAtFit Then
                _model.ZoomRatioAt(_isLeft, pos.X, pos.Y, 2.0)
            Else
                _model.ResetSideOrLinked(_isLeft)
            End If
            e.Handled = True
            Return
        End If

        _dragging = True
        _dragLast = pos
        CaptureMouse()
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If Not _dragging Then Return
        Dim pos As System.Windows.Point = e.GetPosition(Me)
        Dim dx As Double = pos.X - _dragLast.X
        Dim dy As Double = pos.Y - _dragLast.Y
        _dragLast = pos
        If Math.Abs(dx) > 0.0 OrElse Math.Abs(dy) > 0.0 Then
            _model.Pan(_isLeft, dx, dy)
        End If
    End Sub

    Protected Overrides Sub OnMouseLeftButtonUp(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonUp(e)
        If Not _dragging Then Return
        _dragging = False
        If IsMouseCaptured Then ReleaseMouseCapture()
        e.Handled = True
    End Sub

    Protected Overrides Sub OnLostMouseCapture(e As MouseEventArgs)
        MyBase.OnLostMouseCapture(e)
        _dragging = False
    End Sub

    Protected Overrides Sub OnRender(dc As DrawingContext)
        MyBase.OnRender(dc)
        Dim viewW As Double = ActualWidth
        Dim viewH As Double = ActualHeight
        If viewW <= 0.0 OrElse viewH <= 0.0 Then Return

        Dim surround As System.Windows.Media.Brush = TryCast(TryFindResource(FmsEditorPalette.Key("PhotoSurround")), System.Windows.Media.Brush)
        If surround IsNot Nothing Then
            dc.DrawRectangle(surround, Nothing, New Rect(0.0, 0.0, viewW, viewH))
        End If

        EnsureImageSource()
        Dim side As PhotoCompareSide = _model.SideOf(_isLeft)
        If _source Is Nothing OrElse Not side.IsLoaded Then Return

        Dim state As ComparePaneState = _model.StateOf(_isLeft)
        Dim bounds As CompareRect = PhotoCompareMath.DisplayedBounds(state, side.PixelWidth, side.PixelHeight, viewW, viewH)
        Dim destRect As CompareRect = CompareRect.Empty
        Dim srcPixels As Rectangle = Rectangle.Empty
        PhotoCompareMath.ComputeViewport(bounds, side.PixelWidth, side.PixelHeight, viewW, viewH, destRect, srcPixels)
        If destRect.IsEmpty OrElse srcPixels.Width <= 0 OrElse srcPixels.Height <= 0 Then Return

        Dim targetRect As New Rect(destRect.X, destRect.Y, destRect.Width, destRect.Height)
        If srcPixels.X = 0 AndAlso srcPixels.Y = 0 AndAlso
           srcPixels.Width = _source.PixelWidth AndAlso srcPixels.Height = _source.PixelHeight Then
            dc.DrawImage(_source, targetRect)
        Else
            Dim clampedX As Integer = Math.Max(0, Math.Min(_source.PixelWidth - 1, srcPixels.X))
            Dim clampedY As Integer = Math.Max(0, Math.Min(_source.PixelHeight - 1, srcPixels.Y))
            Dim clampedW As Integer = Math.Max(1, Math.Min(_source.PixelWidth - clampedX, srcPixels.Width))
            Dim clampedH As Integer = Math.Max(1, Math.Min(_source.PixelHeight - clampedY, srcPixels.Height))
            Dim cropped As New CroppedBitmap(_source, New Int32Rect(clampedX, clampedY, clampedW, clampedH))
            dc.DrawImage(cropped, targetRect)
        End If
    End Sub

    Private Sub OnViewportChanged(sender As Object, e As EventArgs)
        InvalidateVisual()
    End Sub

    Private Sub OnDocumentChanged(sender As Object, e As EventArgs)
        RebuildImageSource()
        InvalidateVisual()
    End Sub

    Private Sub OnThemeChanged(sender As Object, e As EventArgs)
        InvalidateVisual()
    End Sub

    Private Sub EnsureImageSource()
        Dim side As PhotoCompareSide = _model.SideOf(_isLeft)
        If Not side.IsLoaded Then
            _source = Nothing
            _sourceForBitmap = Nothing
            Return
        End If
        If Not Object.ReferenceEquals(_sourceForBitmap, side.Bitmap) Then
            RebuildImageSource()
        End If
    End Sub

    Private Sub RebuildImageSource()
        Dim side As PhotoCompareSide = _model.SideOf(_isLeft)
        If Not side.IsLoaded Then
            _source = Nothing
            _sourceForBitmap = Nothing
            Return
        End If
        _sourceForBitmap = side.Bitmap
        _source = ToImageSource(side.Bitmap)
    End Sub

End Class
#End If
