#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Imaging

''' <summary>
''' WPF canvas element for the kit image editor (slice 23-O): draws the fitted 32bpp bitmap,
''' crop frame with DPI-scaled grips, and live rubber-band gesture preview. Swallows mouse wheel.
''' </summary>
Friend NotInheritable Class EditorCanvasElement
    Inherits FrameworkElement

    Private Const Crop_Grip_Tolerance As Integer = 7
    Private Const Crop_Grip_Size As Integer = 7
    Private Const Crop_Min_Drag_Pixels As Integer = 2

    Private Shared ReadOnly HairlinePen As System.Windows.Media.Pen = CreateFrozenPen(
        System.Windows.Media.Color.FromRgb(90, 90, 90), 1.0, dashed:=False)
    Private Shared ReadOnly DimShadeBrush As SolidColorBrush = CreateFrozenBrush(
        System.Windows.Media.Color.FromArgb(120, 0, 0, 0))
    Private Shared ReadOnly CropWhitePen As System.Windows.Media.Pen = CreateFrozenPen(
        Colors.White, 1.0, dashed:=False)
    Private Shared ReadOnly CropBlackDashPen As System.Windows.Media.Pen = CreateFrozenPen(
        Colors.Black, 1.0, dashed:=True)
    Private Shared ReadOnly GripFillBrush As SolidColorBrush = CreateFrozenBrush(Colors.White)
    Private Shared ReadOnly GripBorderPen As System.Windows.Media.Pen = CreateFrozenPen(
        Colors.Black, 1.0, dashed:=False)

    Private ReadOnly _model As EditorModel
    Private _source As BitmapSource
    Private _gestureActive As Boolean
    Private _gestureAnchor As System.Drawing.Point
    Private _gestureCurrent As System.Drawing.Point
    Private ReadOnly _brushPoints As New List(Of System.Drawing.Point)()
    Private _cropDragHandle As EditorGeometry.CropHandle = EditorGeometry.CropHandle.None
    Private _cropDragStartRect As Rectangle
    Private _cropDragOrigin As System.Drawing.Point

    Friend Sub New(model As EditorModel)
        If model Is Nothing Then Throw New ArgumentNullException(NameOf(model))
        _model = model
        Focusable = False
        ClipToBounds = True
        UseLayoutRounding = True
        SnapsToDevicePixels = True
        Cursor = Cursors.Cross
        AutomationProperties.SetAutomationId(Me, "editor.canvas")
        AutomationProperties.SetName(Me, Localization.T("Редактирование изображения"))

        _model.ActiveGestureCancel = AddressOf CancelGesture
        AddHandler _model.PixelsChanged, AddressOf OnPixelsChanged
        AddHandler _model.StateChanged, AddressOf OnModelStateChanged
        RebuildImageSource()
    End Sub

    Friend Sub Detach()
        RemoveHandler _model.PixelsChanged, AddressOf OnPixelsChanged
        RemoveHandler _model.StateChanged, AddressOf OnModelStateChanged
    End Sub

    ''' <summary>Converts a GDI+ 32bpp bitmap to a frozen WPF <see cref="BitmapSource"/> without re-encoding PNG.</summary>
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

    Friend Function CancelGesture() As Boolean
        If Not _gestureActive Then Return False
        _gestureActive = False
        If IsMouseCaptured Then ReleaseMouseCapture()

        If _model.CurrentTool = EditorTool.Crop Then
            If _cropDragHandle = EditorGeometry.CropHandle.None Then
                _model.ClearCropFrameIfAny()
            Else
                _model.UpdateCropFrame(_cropDragStartRect)
                _cropDragHandle = EditorGeometry.CropHandle.None
            End If
            InvalidateVisual()
            Return True
        End If

        _brushPoints.Clear()
        InvalidateVisual()
        Return True
    End Function

    Protected Overrides Sub OnPreviewMouseWheel(e As MouseWheelEventArgs)
        ' Always fitted, no zoom, no scroll.
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseLeftButtonDown(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonDown(e)
        If _model.Saving OrElse _model.Document.Bitmap Is Nothing Then Return

        Dim fit As Rectangle = CurrentFitRect()
        If fit.Width <= 0 OrElse fit.Height <= 0 Then Return

        Dim pos As System.Windows.Point = e.GetPosition(Me)
        Dim canvasPt As New System.Drawing.Point(CInt(Math.Round(pos.X)), CInt(Math.Round(pos.Y)))

        ' Double click inside an existing crop frame applies it.
        If e.ClickCount = 2 AndAlso _model.CurrentTool = EditorTool.Crop AndAlso _model.HasCropFrame Then
            Dim onCanvas As Rectangle = EditorGeometry.ImageToCanvas(_model.Document.CropRect, fit, _model.Document.Bitmap.Size)
            If EditorGeometry.CropHandleAt(onCanvas, canvasPt, GripToleranceUnits()) = EditorGeometry.CropHandle.Inside Then
                _model.ApplyCrop()
                e.Handled = True
                Return
            End If
        End If

        If _gestureActive Then Return

        _gestureAnchor = EditorGeometry.CanvasToImage(canvasPt, fit, _model.Document.Bitmap.Size)
        _gestureCurrent = _gestureAnchor
        _brushPoints.Clear()
        If _model.CurrentTool = EditorTool.Brush Then _brushPoints.Add(_gestureAnchor)

        If _model.CurrentTool = EditorTool.Crop Then
            BeginCropDrag(canvasPt, fit)
        End If

        _gestureActive = True
        CaptureMouse()
        InvalidateVisual()
        e.Handled = True
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _model.Document.Bitmap Is Nothing Then Return

        Dim pos As System.Windows.Point = e.GetPosition(Me)
        Dim canvasPt As New System.Drawing.Point(CInt(Math.Round(pos.X)), CInt(Math.Round(pos.Y)))

        If _model.CurrentTool = EditorTool.Crop Then
            UpdateCropCursor(canvasPt)
        Else
            Cursor = Cursors.Cross
        End If

        If Not _gestureActive Then Return

        Dim fit As Rectangle = CurrentFitRect()
        If fit.Width <= 0 OrElse fit.Height <= 0 Then Return

        Dim imagePt As System.Drawing.Point = EditorGeometry.CanvasToImage(canvasPt, fit, _model.Document.Bitmap.Size)
        Dim shiftHeld As Boolean = (Keyboard.Modifiers And ModifierKeys.Shift) = ModifierKeys.Shift

        If _model.CurrentTool = EditorTool.Crop Then
            DragCropTo(imagePt, shiftHeld)
            _gestureCurrent = imagePt
            InvalidateVisual()
            Return
        End If

        If _model.CurrentTool = EditorTool.Brush Then
            If _brushPoints.Count = 0 OrElse _brushPoints(_brushPoints.Count - 1) <> imagePt Then
                _brushPoints.Add(imagePt)
            End If
        ElseIf shiftHeld Then
            imagePt = EditorGeometry.ConstrainToSquare(_gestureAnchor, imagePt)
        End If

        _gestureCurrent = imagePt
        InvalidateVisual()
    End Sub

    Protected Overrides Sub OnMouseLeftButtonUp(e As MouseButtonEventArgs)
        MyBase.OnMouseLeftButtonUp(e)
        If Not _gestureActive Then Return
        _gestureActive = False
        If IsMouseCaptured Then ReleaseMouseCapture()

        If _model.CurrentTool = EditorTool.Crop Then
            Dim cr As Rectangle = _model.Document.CropRect
            If cr.Width < Crop_Min_Drag_Pixels AndAlso cr.Height < Crop_Min_Drag_Pixels Then
                _model.ClearCropFrameIfAny()
            End If
            _cropDragHandle = EditorGeometry.CropHandle.None
            InvalidateVisual()
            e.Handled = True
            Return
        End If

        If _model.CurrentTool = EditorTool.Brush Then
            If _brushPoints.Count > 0 Then
                Dim copy As New List(Of System.Drawing.Point)(_brushPoints)
                _brushPoints.Clear()
                _model.CommitBrush(copy)
            End If
        Else
            Dim rect As Rectangle = EditorGeometry.NormalizeDrag(_gestureAnchor, _gestureCurrent)
            If rect.Width > 0 OrElse rect.Height > 0 Then
                Dim shiftHeld As Boolean = (Keyboard.Modifiers And ModifierKeys.Shift) = ModifierKeys.Shift
                _model.CommitShape(_model.CurrentTool, _gestureAnchor, _gestureCurrent, shiftHeld)
            End If
        End If

        _brushPoints.Clear()
        InvalidateVisual()
        e.Handled = True
    End Sub

    Protected Overrides Sub OnLostMouseCapture(e As MouseEventArgs)
        MyBase.OnLostMouseCapture(e)
        If _gestureActive Then
            CancelGesture()
        End If
    End Sub

    Protected Overrides Sub OnRender(dc As DrawingContext)
        MyBase.OnRender(dc)
        If _source Is Nothing OrElse _model.Document.Bitmap Is Nothing Then Return

        Dim fit As Rectangle = CurrentFitRect()
        If fit.Width <= 0 OrElse fit.Height <= 0 Then Return

        Dim targetRect As New Rect(fit.Left, fit.Top, fit.Width, fit.Height)
        RenderOptions.SetBitmapScalingMode(Me, BitmapScalingMode.HighQuality)
        dc.DrawImage(_source, targetRect)
        dc.DrawRectangle(Nothing, HairlinePen, New Rect(fit.Left - 0.5, fit.Top - 0.5, fit.Width + 1.0, fit.Height + 1.0))

        If _model.CurrentTool = EditorTool.Crop Then
            If _model.HasCropFrame Then RenderCropFrame(dc, fit)
            Return
        End If

        If Not _gestureActive Then Return
        RenderGesturePreview(dc, fit)
    End Sub

    Private Sub BeginCropDrag(canvasPt As System.Drawing.Point, fit As Rectangle)
        _cropDragHandle = EditorGeometry.CropHandle.None
        If _model.HasCropFrame Then
            Dim onCanvas As Rectangle = EditorGeometry.ImageToCanvas(_model.Document.CropRect, fit, _model.Document.Bitmap.Size)
            _cropDragHandle = EditorGeometry.CropHandleAt(onCanvas, canvasPt, GripToleranceUnits())
        End If

        If _cropDragHandle = EditorGeometry.CropHandle.None Then
            Dim initial As Rectangle = EditorGeometry.ClampCropRect(
                New Rectangle(_gestureAnchor, New System.Drawing.Size(1, 1)), _model.Document.Bitmap.Size)
            _model.UpdateCropFrame(initial)
        End If

        _cropDragStartRect = _model.Document.CropRect
        _cropDragOrigin = _gestureAnchor
    End Sub

    Private Sub DragCropTo(imagePt As System.Drawing.Point, shiftHeld As Boolean)
        Dim nextRect As Rectangle
        Select Case _cropDragHandle
            Case EditorGeometry.CropHandle.None
                Dim corner As System.Drawing.Point = If(shiftHeld, EditorGeometry.ConstrainToSquare(_gestureAnchor, imagePt), imagePt)
                nextRect = EditorGeometry.CropFromDrag(_gestureAnchor, corner, _model.Document.Bitmap.Size)
            Case EditorGeometry.CropHandle.Inside
                nextRect = EditorGeometry.MoveCrop(_cropDragStartRect,
                                                   imagePt.X - _cropDragOrigin.X,
                                                   imagePt.Y - _cropDragOrigin.Y,
                                                   _model.Document.Bitmap.Size)
            Case Else
                nextRect = EditorGeometry.ResizeCrop(_cropDragStartRect, _cropDragHandle,
                                                     imagePt, _model.Document.Bitmap.Size)
        End Select
        _model.UpdateCropFrame(nextRect)
    End Sub

    Private Sub UpdateCropCursor(canvasPt As System.Drawing.Point)
        If _gestureActive Then
            Cursor = CursorForHandle(_cropDragHandle)
            Return
        End If
        If Not _model.HasCropFrame Then
            Cursor = Cursors.Cross
            Return
        End If
        Dim fit As Rectangle = CurrentFitRect()
        If fit.Width <= 0 OrElse fit.Height <= 0 Then Return
        Dim onCanvas As Rectangle = EditorGeometry.ImageToCanvas(_model.Document.CropRect, fit, _model.Document.Bitmap.Size)
        Cursor = CursorForHandle(EditorGeometry.CropHandleAt(onCanvas, canvasPt, GripToleranceUnits()))
    End Sub

    Private Shared Function CursorForHandle(handle As EditorGeometry.CropHandle) As Cursor
        Select Case handle
            Case EditorGeometry.CropHandle.TopLeft, EditorGeometry.CropHandle.BottomRight : Return Cursors.SizeNWSE
            Case EditorGeometry.CropHandle.TopRight, EditorGeometry.CropHandle.BottomLeft : Return Cursors.SizeNESW
            Case EditorGeometry.CropHandle.Left, EditorGeometry.CropHandle.Right : Return Cursors.SizeWE
            Case EditorGeometry.CropHandle.Top, EditorGeometry.CropHandle.Bottom : Return Cursors.SizeNS
            Case EditorGeometry.CropHandle.Inside : Return Cursors.SizeAll
            Case Else : Return Cursors.Cross
        End Select
    End Function

    Private Sub RenderCropFrame(dc As DrawingContext, fit As Rectangle)
        Dim frame As Rectangle = EditorGeometry.ImageToCanvas(_model.Document.CropRect, fit, _model.Document.Bitmap.Size)

        DrawBand(dc, fit.Left, fit.Top, fit.Right, frame.Top)
        DrawBand(dc, fit.Left, frame.Bottom, fit.Right, fit.Bottom)
        DrawBand(dc, fit.Left, frame.Top, frame.Left, frame.Bottom)
        DrawBand(dc, frame.Right, frame.Top, fit.Right, frame.Bottom)

        Dim outline As New Rect(frame.Left + 0.5, frame.Top + 0.5,
                                Math.Max(1.0, frame.Width - 1.0), Math.Max(1.0, frame.Height - 1.0))
        dc.DrawRectangle(Nothing, CropWhitePen, outline)
        dc.DrawRectangle(Nothing, CropBlackDashPen, outline)

        Dim grip As Double = GripSizeUnits()
        Dim half As Double = grip / 2.0
        Dim midX As Double = frame.Left + frame.Width / 2.0
        Dim midY As Double = frame.Top + frame.Height / 2.0
        Dim pts As System.Windows.Point() = {
            New System.Windows.Point(frame.Left, frame.Top), New System.Windows.Point(midX, frame.Top),
            New System.Windows.Point(frame.Right, frame.Top), New System.Windows.Point(frame.Right, midY),
            New System.Windows.Point(frame.Right, frame.Bottom), New System.Windows.Point(midX, frame.Bottom),
            New System.Windows.Point(frame.Left, frame.Bottom), New System.Windows.Point(frame.Left, midY)}

        For Each pt As System.Windows.Point In pts
            dc.DrawRectangle(GripFillBrush, GripBorderPen, New Rect(pt.X - half, pt.Y - half, grip, grip))
        Next
    End Sub

    Private Shared Sub DrawBand(dc As DrawingContext, left As Integer, top As Integer, right As Integer, bottom As Integer)
        If right <= left OrElse bottom <= top Then Return
        dc.DrawRectangle(DimShadeBrush, Nothing, New Rect(left, top, right - left, bottom - top))
    End Sub

    Private Sub RenderGesturePreview(dc As DrawingContext, fit As Rectangle)
        Dim bmp As Bitmap = _model.Document.Bitmap
        If bmp Is Nothing OrElse bmp.Width <= 0 OrElse bmp.Height <= 0 Then Return

        Dim scaleX As Double = fit.Width / CDbl(bmp.Width)
        Dim scaleY As Double = fit.Height / CDbl(bmp.Height)
        Dim c As System.Drawing.Color = _model.CurrentColor
        Dim brush As New SolidColorBrush(System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B))
        brush.Freeze()

        dc.PushClip(New RectangleGeometry(New Rect(fit.Left, fit.Top, fit.Width, fit.Height)))
        Try
            If _model.CurrentTool = EditorTool.Brush Then
                RenderBrushPreview(dc, fit, scaleX, scaleY, brush)
            Else
                RenderShapePreview(dc, fit, scaleX, scaleY, brush)
            End If
        Finally
            dc.Pop()
        End Try
    End Sub

    Private Sub RenderBrushPreview(dc As DrawingContext, fit As Rectangle, scaleX As Double, scaleY As Double, brush As SolidColorBrush)
        If _brushPoints.Count = 0 Then Return
        Dim strokeW As Double = Math.Max(1.0, _model.Thickness * Math.Min(scaleX, scaleY))
        If _brushPoints.Count = 1 Then
            Dim cx As Double = fit.Left + _brushPoints(0).X * scaleX
            Dim cy As Double = fit.Top + _brushPoints(0).Y * scaleY
            dc.DrawEllipse(brush, Nothing, New System.Windows.Point(cx, cy), strokeW / 2.0, strokeW / 2.0)
            Return
        End If

        Dim geo As New StreamGeometry()
        Using ctx As StreamGeometryContext = geo.Open()
            ctx.BeginFigure(New System.Windows.Point(fit.Left + _brushPoints(0).X * scaleX,
                                                     fit.Top + _brushPoints(0).Y * scaleY),
                            isFilled:=False, isClosed:=False)
            For i As Integer = 1 To _brushPoints.Count - 1
                ctx.LineTo(New System.Windows.Point(fit.Left + _brushPoints(i).X * scaleX,
                                                    fit.Top + _brushPoints(i).Y * scaleY),
                           isStroked:=True, isSmoothJoin:=True)
            Next
        End Using
        geo.Freeze()
        Dim pen As New System.Windows.Media.Pen(brush, strokeW) With {
            .StartLineCap = PenLineCap.Round,
            .EndLineCap = PenLineCap.Round,
            .LineJoin = PenLineJoin.Round
        }
        pen.Freeze()
        dc.DrawGeometry(Nothing, pen, geo)
    End Sub

    Private Sub RenderShapePreview(dc As DrawingContext, fit As Rectangle, scaleX As Double, scaleY As Double, brush As SolidColorBrush)
        Dim r As Rectangle = EditorGeometry.NormalizeDrag(_gestureAnchor, _gestureCurrent)
        Dim box As New Rect(fit.Left + r.Left * scaleX, fit.Top + r.Top * scaleY,
                            r.Width * scaleX, r.Height * scaleY)
        Dim strokeW As Double = Math.Max(1.0, _model.Thickness * Math.Min(scaleX, scaleY))
        Dim pen As New System.Windows.Media.Pen(brush, strokeW)
        pen.Freeze()

        Select Case _model.CurrentTool
            Case EditorTool.RectangleFilled
                dc.DrawRectangle(brush, Nothing, box)
            Case EditorTool.EllipseFilled
                dc.DrawEllipse(brush, Nothing,
                               New System.Windows.Point(box.Left + box.Width / 2.0, box.Top + box.Height / 2.0),
                               box.Width / 2.0, box.Height / 2.0)
            Case EditorTool.EllipseOutline
                dc.DrawEllipse(Nothing, pen,
                               New System.Windows.Point(box.Left + box.Width / 2.0, box.Top + box.Height / 2.0),
                               box.Width / 2.0, box.Height / 2.0)
            Case Else
                dc.DrawRectangle(Nothing, pen, box)
        End Select
    End Sub

    Private Function CurrentFitRect() As Rectangle
        Dim bmp As Bitmap = _model.Document.Bitmap
        If bmp Is Nothing Then Return Rectangle.Empty
        Dim w As Integer = CInt(Math.Floor(ActualWidth))
        Dim h As Integer = CInt(Math.Floor(ActualHeight))
        If w <= 0 OrElse h <= 0 Then Return Rectangle.Empty
        Return EditorGeometry.FitRect(bmp.Size, New System.Drawing.Size(w, h))
    End Function

    Private Function GripToleranceUnits() As Integer
        Dim factor As Double = Math.Max(1.0, CDbl(DialogLayout.CurrentInterfaceFactor()))
        Return Math.Max(Crop_Grip_Tolerance, CInt(Math.Round(Crop_Grip_Tolerance * factor)))
    End Function

    Private Function GripSizeUnits() As Double
        Dim factor As Double = Math.Max(1.0, CDbl(DialogLayout.CurrentInterfaceFactor()))
        Return Math.Max(CDbl(Crop_Grip_Size), Math.Round(Crop_Grip_Size * factor))
    End Function

    Private Sub RebuildImageSource()
        _source = ToImageSource(_model.Document.Bitmap)
        InvalidateVisual()
    End Sub

    Private Sub OnPixelsChanged(sender As Object, e As EventArgs)
        RebuildImageSource()
    End Sub

    Private Sub OnModelStateChanged(sender As Object, e As EventArgs)
        InvalidateVisual()
    End Sub

    Private Shared Function CreateFrozenBrush(c As System.Windows.Media.Color) As SolidColorBrush
        Dim b As New SolidColorBrush(c)
        b.Freeze()
        Return b
    End Function

    Private Shared Function CreateFrozenPen(c As System.Windows.Media.Color, thickness As Double, dashed As Boolean) As System.Windows.Media.Pen
        Dim b As SolidColorBrush = CreateFrozenBrush(c)
        Dim p As New System.Windows.Media.Pen(b, thickness)
        If dashed Then p.DashStyle = DashStyles.Dash
        p.Freeze()
        Return p
    End Function

End Class
#End If
