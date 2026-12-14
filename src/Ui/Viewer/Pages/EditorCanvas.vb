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
Imports Sza.UiKit.Host
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme

''' <summary>
''' WPF canvas element for the kit image editor (slice 23-O): draws the fitted 32bpp bitmap (or the colour
''' preview while values are pending), crop frame with DPI-scaled grips, and the live gesture preview - the
''' rubber band, the brush stroke and the eraser stroke. A text click is reported to the body. Swallows mouse wheel.
''' </summary>
Friend NotInheritable Class EditorCanvasElement
    Inherits FrameworkElement

    Private Const Crop_Grip_Tolerance As Integer = 7
    Private Const Crop_Grip_Size As Integer = 7
    Private Const Crop_Min_Drag_Pixels As Integer = 2

    Private ReadOnly _model As EditorModel
    Private _themeHost As IKitHost
    Private _hairlineBrush As System.Windows.Media.Brush
    Private _hairlinePen As System.Windows.Media.Pen
    Private _cropLightBrush As System.Windows.Media.Brush
    Private _cropLightPen As System.Windows.Media.Pen
    Private _cropDarkBrush As System.Windows.Media.Brush
    Private _cropDarkDashPen As System.Windows.Media.Pen
    Private _gripBorderBrush As System.Windows.Media.Brush
    Private _gripBorderPen As System.Windows.Media.Pen
    Private _source As BitmapSource
    ' The picture without drawings as the eraser preview shows it, converted once per base picture.
    Private _underlay As BitmapSource
    Private _underlayOf As Bitmap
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
        ' A picture is never mirrored: in a right-to-left window WPF would flip everything OnRender draws.
        ' The pointer is read in this element's own coordinates, so it stays aligned with the drawing.
        FlowDirection = System.Windows.FlowDirection.LeftToRight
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
        _themeHost = KitApp.Host
        If _themeHost IsNot Nothing Then
            AddHandler _themeHost.ThemeChanged, AddressOf OnThemeChanged
        End If
        RebuildImageSource()
    End Sub

    ''' <summary>A click with the text tool, in picture pixels; the body asks for the text.</summary>
    Friend Event TextRequested(origin As System.Drawing.Point)

    Friend Sub Detach()
        _underlay = Nothing
        _underlayOf = Nothing
        RemoveHandler _model.PixelsChanged, AddressOf OnPixelsChanged
        RemoveHandler _model.StateChanged, AddressOf OnModelStateChanged
        If _themeHost IsNot Nothing Then
            RemoveHandler _themeHost.ThemeChanged, AddressOf OnThemeChanged
            _themeHost = Nothing
        End If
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
        If Not _model.CanEdit OrElse _model.Document.Bitmap Is Nothing Then Return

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
        ' Text goes where the click is, so a click beside the picture places nothing.
        If _model.CurrentTool = EditorTool.Text AndAlso Not fit.Contains(canvasPt) Then Return
        If _model.CurrentTool = EditorTool.Eraser AndAlso Not PrepareUnderlay() Then
            e.Handled = True
            Return
        End If

        _gestureAnchor = EditorGeometry.CanvasToImage(canvasPt, fit, _model.Document.Bitmap.Size)
        _gestureCurrent = _gestureAnchor
        _brushPoints.Clear()
        If IsFreehand(_model.CurrentTool) Then _brushPoints.Add(_gestureAnchor)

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

        If _model.Adjusting Then
            Cursor = Cursors.Arrow
            Return
        End If
        Select Case _model.CurrentTool
            Case EditorTool.Crop : UpdateCropCursor(canvasPt)
            Case EditorTool.Text : Cursor = Cursors.IBeam
            Case Else : Cursor = Cursors.Cross
        End Select

        If Not _gestureActive OrElse _model.CurrentTool = EditorTool.Text Then Return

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

        If IsFreehand(_model.CurrentTool) Then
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

        If _model.CurrentTool = EditorTool.Text Then
            InvalidateVisual()
            e.Handled = True
            RaiseEvent TextRequested(_gestureAnchor)
            Return
        End If

        If IsFreehand(_model.CurrentTool) Then
            If _brushPoints.Count > 0 Then
                Dim copy As New List(Of System.Drawing.Point)(_brushPoints)
                _brushPoints.Clear()
                If _model.CurrentTool = EditorTool.Eraser Then
                    _model.CommitErase(copy)
                Else
                    _model.CommitBrush(copy)
                End If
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
        Dim hairline As System.Windows.Media.Pen = ResolvePen("CropFrameInk", False, _hairlineBrush, _hairlinePen)
        If hairline IsNot Nothing Then
            dc.DrawRectangle(Nothing, hairline, New Rect(fit.Left - 0.5, fit.Top - 0.5, fit.Width + 1.0, fit.Height + 1.0))
        End If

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

        Dim shade As System.Windows.Media.Brush = ResolveBrush("CropShade")
        If shade IsNot Nothing Then
            DrawBand(dc, shade, fit.Left, fit.Top, fit.Right, frame.Top)
            DrawBand(dc, shade, fit.Left, frame.Bottom, fit.Right, fit.Bottom)
            DrawBand(dc, shade, fit.Left, frame.Top, frame.Left, frame.Bottom)
            DrawBand(dc, shade, frame.Right, frame.Top, fit.Right, frame.Bottom)
        End If

        Dim outline As New Rect(frame.Left + 0.5, frame.Top + 0.5,
                                Math.Max(1.0, frame.Width - 1.0), Math.Max(1.0, frame.Height - 1.0))
        Dim cropLight As System.Windows.Media.Pen = ResolvePen("CropOutlineLight", False, _cropLightBrush, _cropLightPen)
        Dim cropDarkDash As System.Windows.Media.Pen = ResolvePen("CropOutlineDark", True, _cropDarkBrush, _cropDarkDashPen)
        If cropLight IsNot Nothing Then dc.DrawRectangle(Nothing, cropLight, outline)
        If cropDarkDash IsNot Nothing Then dc.DrawRectangle(Nothing, cropDarkDash, outline)

        Dim grip As Double = GripSizeUnits()
        Dim half As Double = grip / 2.0
        Dim midX As Double = frame.Left + frame.Width / 2.0
        Dim midY As Double = frame.Top + frame.Height / 2.0
        Dim pts As System.Windows.Point() = {
            New System.Windows.Point(frame.Left, frame.Top), New System.Windows.Point(midX, frame.Top),
            New System.Windows.Point(frame.Right, frame.Top), New System.Windows.Point(frame.Right, midY),
            New System.Windows.Point(frame.Right, frame.Bottom), New System.Windows.Point(midX, frame.Bottom),
            New System.Windows.Point(frame.Left, frame.Bottom), New System.Windows.Point(frame.Left, midY)}

        Dim gripFill As System.Windows.Media.Brush = ResolveBrush("CropOutlineLight")
        Dim gripBorder As System.Windows.Media.Pen = ResolvePen("CropOutlineDark", False, _gripBorderBrush, _gripBorderPen)
        For Each pt As System.Windows.Point In pts
            dc.DrawRectangle(gripFill, gripBorder, New Rect(pt.X - half, pt.Y - half, grip, grip))
        Next
    End Sub

    Private Shared Sub DrawBand(dc As DrawingContext, shade As System.Windows.Media.Brush, left As Integer, top As Integer, right As Integer, bottom As Integer)
        If right <= left OrElse bottom <= top Then Return
        dc.DrawRectangle(shade, Nothing, New Rect(left, top, right - left, bottom - top))
    End Sub

    Private Sub RenderGesturePreview(dc As DrawingContext, fit As Rectangle)
        Dim bmp As Bitmap = _model.Document.Bitmap
        If bmp Is Nothing OrElse bmp.Width <= 0 OrElse bmp.Height <= 0 Then Return

        Dim scaleX As Double = fit.Width / CDbl(bmp.Width)
        Dim scaleY As Double = fit.Height / CDbl(bmp.Height)
        Dim c As System.Drawing.Color = _model.CurrentColor
        ' Content exception (UI-46 / FMSWIN-0530): user drawing colour, not chrome.
        Dim brush As New SolidColorBrush(System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B))
        brush.Freeze()

        dc.PushClip(New RectangleGeometry(New Rect(fit.Left, fit.Top, fit.Width, fit.Height)))
        Try
            Select Case _model.CurrentTool
                Case EditorTool.Brush
                    RenderBrushPreview(dc, fit, scaleX, scaleY, brush)
                Case EditorTool.Eraser
                    RenderEraserPreview(dc, fit, scaleX, scaleY, brush)
                Case EditorTool.Text
                    ' Nothing to preview before the text is typed.
                Case Else
                    RenderShapePreview(dc, fit, scaleX, scaleY, brush)
            End Select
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

        dc.DrawGeometry(Nothing, RoundPen(brush, strokeW), StrokePath(fit, scaleX, scaleY))
    End Sub

    ''' <summary>Shows the picture without drawings inside the eraser's stroke.</summary>
    Private Sub RenderEraserPreview(dc As DrawingContext, fit As Rectangle, scaleX As Double, scaleY As Double, brush As SolidColorBrush)
        If _underlay Is Nothing OrElse _brushPoints.Count = 0 Then Return
        Dim strokeW As Double = Math.Max(1.0, _model.Document.EraserWidth * Math.Min(scaleX, scaleY))

        Dim covered As Geometry
        If _brushPoints.Count = 1 Then
            covered = New EllipseGeometry(New System.Windows.Point(fit.Left + _brushPoints(0).X * scaleX,
                                                                   fit.Top + _brushPoints(0).Y * scaleY),
                                          strokeW / 2.0, strokeW / 2.0)
        Else
            covered = StrokePath(fit, scaleX, scaleY).GetWidenedPathGeometry(RoundPen(brush, strokeW))
        End If

        Dim whole As New Rect(fit.Left, fit.Top, fit.Width, fit.Height)
        dc.PushClip(covered)
        Try
            ' The surround first: where the picture underneath is transparent, it must show through.
            Dim surround As System.Windows.Media.Brush = ResolveBrush("PhotoSurround")
            If surround IsNot Nothing Then dc.DrawRectangle(surround, Nothing, whole)
            dc.DrawImage(_underlay, whole)
        Finally
            dc.Pop()
        End Try
    End Sub

    Private Function StrokePath(fit As Rectangle, scaleX As Double, scaleY As Double) As StreamGeometry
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
        Return geo
    End Function

    Private Shared Function RoundPen(brush As SolidColorBrush, width As Double) As System.Windows.Media.Pen
        Dim pen As New System.Windows.Media.Pen(brush, width) With {
            .StartLineCap = PenLineCap.Round,
            .EndLineCap = PenLineCap.Round,
            .LineJoin = PenLineJoin.Round
        }
        pen.Freeze()
        Return pen
    End Function

    Private Shared Function IsFreehand(tool As EditorTool) As Boolean
        Return tool = EditorTool.Brush OrElse tool = EditorTool.Eraser
    End Function

    Private Function PrepareUnderlay() As Boolean
        Dim underneath As Bitmap = _model.EraserUnderlay()
        If underneath Is Nothing Then Return False
        If underneath IsNot _underlayOf OrElse _underlay Is Nothing Then
            _underlay = ToImageSource(underneath)
            _underlayOf = underneath
        End If
        Return _underlay IsNot Nothing
    End Function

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
        _source = ToImageSource(If(_model.PreviewBitmap, _model.Document.Bitmap))
        InvalidateVisual()
    End Sub

    Private Sub OnPixelsChanged(sender As Object, e As EventArgs)
        RebuildImageSource()
    End Sub

    Private Sub OnModelStateChanged(sender As Object, e As EventArgs)
        InvalidateVisual()
    End Sub

    Private Sub OnThemeChanged(sender As Object, e As EventArgs)
        InvalidateVisual()
    End Sub

    Private Function ResolveBrush(role As String) As System.Windows.Media.Brush
        Return TryCast(TryFindResource(FmsEditorPalette.Key(role)), System.Windows.Media.Brush)
    End Function

    Private Function ResolvePen(role As String, dashed As Boolean,
                                ByRef cachedBrush As System.Windows.Media.Brush,
                                ByRef cachedPen As System.Windows.Media.Pen) As System.Windows.Media.Pen
        Dim b As System.Windows.Media.Brush = ResolveBrush(role)
        If b Is Nothing Then Return Nothing
        If b IsNot cachedBrush OrElse cachedPen Is Nothing Then
            cachedBrush = b
            Dim p As New System.Windows.Media.Pen(b, 1.0)
            If dashed Then p.DashStyle = DashStyles.Dash
            p.Freeze()
            cachedPen = p
        End If
        Return cachedPen
    End Function

End Class
#End If
