#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Host-free editable image document (slice 23-E): holds the working 32bppArgb bitmap, undo/redo history,
''' active tool/colour/thickness/crop state, drawing primitives and save workflow.
''' </summary>
Friend NotInheritable Class EditorDocument
    Implements IDisposable

    Friend Const Default_Thickness As Integer = 4
    Friend Const Min_Thickness As Integer = 1
    Friend Const Max_Thickness As Integer = 64

    Private ReadOnly _sourcePath As String
    Private ReadOnly _orientationPolicy As ExifOrientationPolicy
    Private ReadOnly _undoHistory As EditorUndoStack

    Private _originalBytes As Byte()
    Private _bitmap As Bitmap
    Private _replaceRefusal As ImageFileWriter.ReplaceRefusal
    Private _currentTool As EditorTool = EditorTool.Brush
    Private _currentColor As Color = Color.Red
    Private _thickness As Integer = Default_Thickness
    Private _hasCropFrame As Boolean
    Private _cropRect As Rectangle = Rectangle.Empty
    Private _changed As Boolean
    Private _editsMade As Integer
    Private _saveAsFolder As String = ""
    Private _saveAsStem As String = ""
    Private _disposed As Boolean

    ' The picture without drawings, which the eraser puts back (FMSWIN-0545): the loaded one
    ' (re-decoded on demand, or a kept copy for an in-memory document) with every change of the
    ' whole picture repeated over it. Built only when asked, and kept until that record changes.
    Private _loadPristine As Func(Of Bitmap)
    Private _keptOriginal As Bitmap
    Private _wholeChanges As WholeChange
    Private _base As Bitmap
    Private _baseChanges As WholeChange

    ''' <summary>Optional save writer override for unit tests; defaults to <see cref="ImageFileWriter.SaveAsync"/>.</summary>
    Friend Property SaveWriter As Func(Of Bitmap, String, Byte(), ExifOrientationPolicy, Task)

    ''' <summary>One change of the whole picture, linked to the one before it.</summary>
    Private NotInheritable Class WholeChange

        Friend Sub New(earlier As WholeChange, apply As Func(Of Bitmap, Bitmap))
            Me.Earlier = earlier
            Me.Apply = apply
        End Sub

        Friend ReadOnly Property Earlier As WholeChange
        Friend ReadOnly Property Apply As Func(Of Bitmap, Bitmap)

    End Class

    Private Sub New(sourcePath As String, bitmap As Bitmap, originalBytes As Byte(),
                    orientationPolicy As ExifOrientationPolicy, refusal As ImageFileWriter.ReplaceRefusal,
                    Optional undoHistory As EditorUndoStack = Nothing,
                    Optional loadPristine As Func(Of Bitmap) = Nothing)
        _sourcePath = If(sourcePath, "")
        _bitmap = bitmap
        _originalBytes = originalBytes
        _orientationPolicy = orientationPolicy
        _replaceRefusal = refusal
        _undoHistory = If(undoHistory, New EditorUndoStack())
        If loadPristine Is Nothing Then
            _keptOriginal = ToEditableCopy(bitmap)
            _loadPristine = Function() ToEditableCopy(_keptOriginal)
        Else
            _loadPristine = loadPristine
        End If
    End Sub

    Friend Shared Function TryLoad(filePath As String, exifAutoRotate As Boolean,
                                   ByRef refusal As String) As EditorDocument
        refusal = Nothing
        If String.IsNullOrEmpty(filePath) Then
            refusal = Localization.T("Не удалось открыть изображение для правки")
            Return Nothing
        End If

        Dim policy As ExifOrientationPolicy = If(exifAutoRotate,
                                                 ExifOrientationPolicy.PixelsAreUpright,
                                                 ExifOrientationPolicy.PixelsAreRaw)
        Dim bytes As Byte()
        Dim editable As Bitmap
        Dim extension As String
        Try
            bytes = File.ReadAllBytes(filePath)
            extension = Path.GetExtension(filePath).ToLowerInvariant()
            editable = DecodeEditable(bytes, extension, policy)
            If editable Is Nothing Then
                refusal = Localization.T("Не удалось открыть изображение для правки")
                Return Nothing
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Image editor: opening " & filePath, ex)
            refusal = Localization.T("Не удалось открыть изображение для правки")
            Return Nothing
        End Try

        Dim replaceRefusal As ImageFileWriter.ReplaceRefusal = ImageFileWriter.CanReplaceOriginal(filePath)
        Return New EditorDocument(filePath, editable, bytes, policy, replaceRefusal,
                                  loadPristine:=Function() DecodeEditable(bytes, extension, policy))
    End Function

    ''' <summary>The file's bytes as the editor's own 32bpp picture; Nothing when the decoder returns none.</summary>
    Private Shared Function DecodeEditable(bytes As Byte(), extension As String,
                                           policy As ExifOrientationPolicy) As Bitmap
        Using stream As New MemoryStream(bytes, writable:=False)
            Dim decoded As Image
            If ImageDecoderProvider.Decoder_Backed_Extensions.Contains(extension) Then
                decoded = ImageDecoderProvider.Current.DecodeToImage(stream)
            Else
                decoded = Image.FromStream(stream)
            End If
            If decoded Is Nothing Then Return Nothing
            Using decoded
                If policy = ExifOrientationPolicy.PixelsAreUpright Then
                    FileManager.ApplyExifOrientation(decoded)
                End If
                Return ToEditableCopy(decoded)
            End Using
        End Using
    End Function

    ''' <summary>Creates an in-memory document over <paramref name="bitmap"/> without file I/O (tests and probe scenes).</summary>
    Friend Shared Function FromBitmap(bitmap As Bitmap,
                                      Optional sourcePath As String = "sample.png",
                                      Optional refusal As ImageFileWriter.ReplaceRefusal = ImageFileWriter.ReplaceRefusal.None,
                                      Optional exifAutoRotate As Boolean = True,
                                      Optional undoHistory As EditorUndoStack = Nothing) As EditorDocument
        If bitmap Is Nothing Then Throw New ArgumentNullException(NameOf(bitmap))
        Dim copy As Bitmap = ToEditableCopy(bitmap)
        Dim policy As ExifOrientationPolicy = If(exifAutoRotate,
                                                 ExifOrientationPolicy.PixelsAreUpright,
                                                 ExifOrientationPolicy.PixelsAreRaw)
        Return New EditorDocument(sourcePath, copy, Array.Empty(Of Byte)(), policy, refusal, undoHistory)
    End Function

    ''' <summary>In-memory 1600 x 1000 picture for the layout probe and catalog scans (no file I/O).</summary>
    Friend Shared Function Probe() As EditorDocument
        Dim bmp As New Bitmap(1600, 1000, PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(bmp)
            Using bg As New SolidBrush(Color.FromArgb(255, 48, 72, 96))
                g.FillRectangle(bg, 0, 0, bmp.Width, bmp.Height)
            End Using
            Using accent As New SolidBrush(Color.FromArgb(255, 224, 168, 84))
                g.FillEllipse(accent, 180, 140, 260, 260)
            End Using
        End Using
        Return New EditorDocument("sample.jpg", bmp, Array.Empty(Of Byte)(),
                                  ExifOrientationPolicy.PixelsAreUpright,
                                  ImageFileWriter.ReplaceRefusal.None)
    End Function

    Friend ReadOnly Property SourcePath As String
        Get
            Return _sourcePath
        End Get
    End Property

    Friend ReadOnly Property OrientationPolicy As ExifOrientationPolicy
        Get
            Return _orientationPolicy
        End Get
    End Property

    Friend ReadOnly Property Bitmap As Bitmap
        Get
            Return _bitmap
        End Get
    End Property

    Friend ReadOnly Property Width As Integer
        Get
            Return If(_bitmap IsNot Nothing, _bitmap.Width, 0)
        End Get
    End Property

    Friend ReadOnly Property Height As Integer
        Get
            Return If(_bitmap IsNot Nothing, _bitmap.Height, 0)
        End Get
    End Property

    Friend Property ReplaceRefusal As ImageFileWriter.ReplaceRefusal
        Get
            Return _replaceRefusal
        End Get
        Set(value As ImageFileWriter.ReplaceRefusal)
            _replaceRefusal = value
        End Set
    End Property

    Friend Property CurrentTool As EditorTool
        Get
            Return _currentTool
        End Get
        Set(value As EditorTool)
            _currentTool = value
        End Set
    End Property

    Friend Property CurrentColor As Color
        Get
            Return _currentColor
        End Get
        Set(value As Color)
            _currentColor = value
        End Set
    End Property

    Friend Property Thickness As Integer
        Get
            Return _thickness
        End Get
        Set(value As Integer)
            _thickness = Math.Max(Min_Thickness, Math.Min(Max_Thickness, value))
        End Set
    End Property

    Friend ReadOnly Property HasCropFrame As Boolean
        Get
            Return _hasCropFrame
        End Get
    End Property

    Friend ReadOnly Property CropRect As Rectangle
        Get
            Return _cropRect
        End Get
    End Property

    Friend ReadOnly Property CanUndo As Boolean
        Get
            Return _undoHistory.CanUndo
        End Get
    End Property

    Friend ReadOnly Property CanRedo As Boolean
        Get
            Return _undoHistory.CanRedo
        End Get
    End Property

    Friend ReadOnly Property UndoCount As Integer
        Get
            Return _undoHistory.Count
        End Get
    End Property

    Friend ReadOnly Property StepsWereDropped As Boolean
        Get
            Return _undoHistory.StepsWereDropped
        End Get
    End Property

    Friend ReadOnly Property Changed As Boolean
        Get
            Return _changed
        End Get
    End Property

    Friend ReadOnly Property EditsMade As Integer
        Get
            Return _editsMade
        End Get
    End Property

    Friend ReadOnly Property SaveAsFolder As String
        Get
            Return _saveAsFolder
        End Get
    End Property

    Friend ReadOnly Property SaveAsStem As String
        Get
            Return _saveAsStem
        End Get
    End Property

    Friend Sub SetSaveAsDefaults(folder As String, entryName As String)
        _saveAsFolder = If(folder, "")
        Dim segment As String = If(entryName, "")
        Dim cut As Integer = segment.LastIndexOfAny(New Char() {"/"c, "\"c})
        If cut >= 0 Then segment = segment.Substring(cut + 1)
        Dim dot As Integer = segment.LastIndexOf("."c)
        _saveAsStem = If(dot > 0, segment.Substring(0, dot), segment)
    End Sub

    Friend Sub SetCropFrame(rect As Rectangle)
        If _bitmap Is Nothing Then Return
        Dim clamped As Rectangle = EditorGeometry.ClampCropRect(rect, _bitmap.Size)
        If clamped.Width <= 0 OrElse clamped.Height <= 0 Then
            ClearCropFrame()
            Return
        End If
        _cropRect = clamped
        _hasCropFrame = True
    End Sub

    Friend Sub ClearCropFrame()
        _hasCropFrame = False
        _cropRect = Rectangle.Empty
    End Sub

    Friend Function ApplyCrop(Optional ByRef errorMessage As String = Nothing) As Boolean
        errorMessage = Nothing
        If _bitmap Is Nothing OrElse Not _hasCropFrame Then Return False

        Dim rect As Rectangle = EditorGeometry.ClampCropRect(_cropRect, _bitmap.Size)
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return False

        If rect.Width = _bitmap.Width AndAlso rect.Height = _bitmap.Height Then
            ClearCropFrame()
            Return False
        End If

        Return ApplyWholePictureChange(Function(source) EditorImageOps.CropTo(source, rect),
                                       "Image editor: applying the crop",
                                       Function(reason) Localization.TF("Не удалось обрезать: {0}", reason),
                                       errorMessage)
    End Function

    Friend Function Rotate(clockwise As Boolean, Optional ByRef errorMessage As String = Nothing) As Boolean
        Return ApplyWholePictureChange(Function(source) EditorImageOps.Rotate90(source, clockwise),
                                       "Image editor: rotating", AddressOf TurnFailure, errorMessage)
    End Function

    Friend Function RotateHalf(Optional ByRef errorMessage As String = Nothing) As Boolean
        Return ApplyWholePictureChange(Function(source) EditorImageOps.Rotate180(source),
                                       "Image editor: rotating by 180", AddressOf TurnFailure, errorMessage)
    End Function

    Friend Function Flip(horizontal As Boolean, Optional ByRef errorMessage As String = Nothing) As Boolean
        Return ApplyWholePictureChange(Function(source) EditorImageOps.Mirror(source, horizontal),
                                       "Image editor: flipping", AddressOf TurnFailure, errorMessage)
    End Function

    ''' <summary>Applies the colour values to the picture as one history step; neutral values do nothing.</summary>
    Friend Function ApplyAdjustment(values As EditorAdjustment,
                                    Optional ByRef errorMessage As String = Nothing) As Boolean
        errorMessage = Nothing
        If values Is Nothing OrElse values.IsNeutral Then Return False
        Return ApplyWholePictureChange(Function(source) EditorImageOps.Adjust(source, values),
                                       "Image editor: adjusting colours",
                                       Function(reason) Localization.TF("Не удалось изменить цвета: {0}", reason),
                                       errorMessage)
    End Function

    Friend Function Undo() As Boolean
        If Not _undoHistory.CanUndo OrElse _bitmap Is Nothing Then Return False
        ClearCropFrame()
        Dim previous As Bitmap = _undoHistory.Undo(_bitmap, _wholeChanges)
        If previous Is Nothing Then Return False
        _bitmap = previous
        _wholeChanges = TryCast(_undoHistory.TagOf(previous), WholeChange)
        Return True
    End Function

    Friend Function Redo() As Boolean
        If Not _undoHistory.CanRedo OrElse _bitmap Is Nothing Then Return False
        ClearCropFrame()
        Dim target As Bitmap = _undoHistory.Redo(_bitmap, _wholeChanges)
        If target Is Nothing Then Return False
        _bitmap = target
        _wholeChanges = TryCast(_undoHistory.TagOf(target), WholeChange)
        Return True
    End Function

    Friend Sub DrawShape(tool As EditorTool, anchor As Point, current As Point, squared As Boolean)
        If _bitmap Is Nothing Then Return
        If Not EditorToolCatalog.IsShape(tool) Then Return

        Dim endPoint As Point = If(squared, EditorGeometry.ConstrainToSquare(anchor, current), current)
        Dim rect As Rectangle = EditorGeometry.NormalizeDrag(anchor, endPoint)
        If rect.Width <= 0 AndAlso rect.Height <= 0 Then Return

        _undoHistory.Push(_bitmap, _wholeChanges)
        Using g As Graphics = Graphics.FromImage(_bitmap)
            PaintShape(g, tool, anchor, endPoint, _currentColor, _thickness)
        End Using
        CommitEdit()
    End Sub

    Friend Sub DrawBrush(points As IReadOnlyList(Of Point))
        If _bitmap Is Nothing OrElse points Is Nothing OrElse points.Count = 0 Then Return

        _undoHistory.Push(_bitmap, _wholeChanges)
        Using g As Graphics = Graphics.FromImage(_bitmap)
            PaintBrush(g, points, _currentColor, _thickness)
        End Using
        CommitEdit()
    End Sub

    ''' <summary>Places one line of text at <paramref name="origin"/> in the current colour; blank text does nothing.</summary>
    Friend Function DrawText(text As String, origin As Point, size As Integer,
                             Optional ByRef errorMessage As String = Nothing) As Boolean
        errorMessage = Nothing
        If _bitmap Is Nothing OrElse String.IsNullOrWhiteSpace(text) Then Return False

        _undoHistory.Push(_bitmap, _wholeChanges)
        Try
            EditorImageOps.DrawText(_bitmap, text, origin, _currentColor, size)
        Catch ex As Exception
            AppFileLogger.LogException("Image editor: placing text", ex)
            _undoHistory.Pop()?.Dispose()
            errorMessage = Localization.TF("Не удалось добавить текст: {0}", FailureText.Describe(ex))
            Return False
        End Try
        CommitEdit()
        Return True
    End Function

    ''' <summary>The eraser is twice as wide as the current thickness, as on Android.</summary>
    Friend ReadOnly Property EraserWidth As Integer
        Get
            Return _thickness * 2
        End Get
    End Property

    ''' <summary>One eraser stroke: puts the picture without drawings back under it. A stroke that changes
    ''' nothing adds no history step.</summary>
    Friend Function EraseStroke(points As IReadOnlyList(Of Point),
                                Optional ByRef errorMessage As String = Nothing) As Boolean
        errorMessage = Nothing
        If _bitmap Is Nothing OrElse points Is Nothing OrElse points.Count = 0 Then Return False

        Dim underneath As Bitmap = BasePicture(errorMessage)
        If underneath Is Nothing Then Return False

        Dim pushed As Boolean = False
        Try
            If Not EditorImageOps.RestoreStroke(_bitmap, underneath, points, EraserWidth, apply:=False) Then Return False
            _undoHistory.Push(_bitmap, _wholeChanges)
            pushed = True
            EditorImageOps.RestoreStroke(_bitmap, underneath, points, EraserWidth, apply:=True)
        Catch ex As Exception
            AppFileLogger.LogException("Image editor: erasing", ex)
            If pushed Then _undoHistory.Pop()?.Dispose()
            errorMessage = Localization.TF("Ластик недоступен: {0}", FailureText.Describe(ex))
            Return False
        End Try
        CommitEdit()
        Return True
    End Function

    ''' <summary>The picture without any drawing: the loaded one with every change of the whole picture. Built on
    ''' first use and kept until that record changes; the document owns it. Nothing when it cannot be built.</summary>
    Friend Function BasePicture(Optional ByRef errorMessage As String = Nothing) As Bitmap
        errorMessage = Nothing
        If _bitmap Is Nothing Then Return Nothing
        If _base IsNot Nothing AndAlso _baseChanges Is _wholeChanges Then Return _base
        DropBase()

        Dim pending As New Stack(Of WholeChange)()
        Dim walk As WholeChange = _wholeChanges
        While walk IsNot Nothing
            pending.Push(walk)
            walk = walk.Earlier
        End While

        Dim built As Bitmap = Nothing
        Try
            built = _loadPristine.Invoke()
            While built IsNot Nothing AndAlso pending.Count > 0
                Dim following As Bitmap = pending.Pop().Apply.Invoke(built)
                built.Dispose()
                built = following
            End While
            If built Is Nothing OrElse built.Size <> _bitmap.Size Then
                Throw New InvalidOperationException("The picture without drawings does not match the edited one.")
            End If
        Catch ex As Exception
            built?.Dispose()
            AppFileLogger.LogException("Image editor: rebuilding the picture without drawings", ex)
            errorMessage = Localization.TF("Ластик недоступен: {0}", FailureText.Describe(ex))
            Return Nothing
        End Try

        _base = built
        _baseChanges = _wholeChanges
        Return _base
    End Function

    Private Sub DropBase()
        _base?.Dispose()
        _base = Nothing
        _baseChanges = Nothing
    End Sub

    Private Sub CommitEdit()
        _undoHistory.ClearRedo()
        _changed = True
        _editsMade += 1
    End Sub

    Friend Shared Sub PaintShape(g As Graphics, tool As EditorTool, anchor As Point, current As Point,
                                 color As Color, thickness As Integer)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim rect As Rectangle = EditorGeometry.NormalizeDrag(anchor, current)
        Select Case tool
            Case EditorTool.RectangleFilled
                Using fill As New SolidBrush(color)
                    g.FillRectangle(fill, rect)
                End Using
            Case EditorTool.EllipseFilled
                Using fill As New SolidBrush(color)
                    g.FillEllipse(fill, rect)
                End Using
            Case EditorTool.EllipseOutline
                Using pen As New Pen(color, thickness)
                    g.DrawEllipse(pen, rect)
                End Using
            Case Else
                Using pen As New Pen(color, thickness)
                    g.DrawRectangle(pen, rect)
                End Using
        End Select
    End Sub

    Friend Shared Sub PaintBrush(g As Graphics, points As IReadOnlyList(Of Point),
                                 color As Color, thickness As Integer)
        If points Is Nothing OrElse points.Count = 0 Then Return
        g.SmoothingMode = SmoothingMode.AntiAlias

        If points.Count = 1 Then
            Dim radius As Single = thickness / 2.0F
            Using fill As New SolidBrush(color)
                g.FillEllipse(fill, points(0).X - radius, points(0).Y - radius, thickness, thickness)
            End Using
            Return
        End If

        Dim arr(points.Count - 1) As Point
        For i As Integer = 0 To points.Count - 1
            arr(i) = points(i)
        Next
        Using pen As New Pen(color, thickness)
            pen.StartCap = LineCap.Round
            pen.EndCap = LineCap.Round
            pen.LineJoin = LineJoin.Round
            g.DrawLines(pen, arr)
        End Using
    End Sub

    ''' <summary>
    ''' Encodes and writes the bitmap to <paramref name="target"/>. Returns Nothing on success or a localized
    ''' error sentence on failure.
    ''' </summary>
    Friend Async Function SaveAsync(target As String, overOriginal As Boolean,
                                    ct As CancellationToken) As Task(Of String)
        If _bitmap Is Nothing OrElse String.IsNullOrEmpty(target) Then
            Return Localization.TF("Не удалось сохранить: {0}", Localization.T("файл не найден"))
        End If
        If ct.IsCancellationRequested Then Return Nothing

        Try
            If SaveWriter IsNot Nothing Then
                Await SaveWriter.Invoke(_bitmap, target, _originalBytes, _orientationPolicy)
            Else
                Await ImageFileWriter.SaveAsync(_bitmap, target, _originalBytes, _orientationPolicy)
            End If
            Return Nothing
        Catch ex As ImageFileWriter.ImageSaveIncompleteException
            AppFileLogger.LogException("Image editor: saving " & target & " stopped half way", ex)
            Return Localization.TF("Не удалось сохранить, и оригинал не вернулся на место. Оригинал: {0}; правка: {1}",
                                   ex.OriginalNowAt, ex.EditAt)
        Catch ex As Exception
            AppFileLogger.LogException("Image editor: saving " & target, ex)
            Return Localization.TF("Не удалось сохранить: {0}", FailureText.Describe(ex))
        End Try
    End Function

    Friend Function SnapshotByteSize() As Long
        If _bitmap Is Nothing Then Return 0
        Return EditorUndoStack.SnapshotBytes(_bitmap.Width, _bitmap.Height)
    End Function

    Private Shared Function TurnFailure(reason As String) As String
        Return Localization.TF("Не удалось повернуть или отразить: {0}", reason)
    End Function

    Private Function ApplyWholePictureChange(make As Func(Of Bitmap, Bitmap), logContext As String,
                                             describeFailure As Func(Of String, String),
                                             ByRef errorMessage As String) As Boolean
        errorMessage = Nothing
        If _bitmap Is Nothing Then Return False

        Dim changedBmp As Bitmap
        Try
            changedBmp = make(_bitmap)
        Catch ex As Exception
            AppFileLogger.LogException(logContext, ex)
            errorMessage = describeFailure(FailureText.Describe(ex))
            Return False
        End Try
        If changedBmp Is Nothing Then Return False

        _undoHistory.Push(_bitmap, _wholeChanges)
        _wholeChanges = New WholeChange(_wholeChanges, make)

        Dim replaced As Bitmap = _bitmap
        _bitmap = changedBmp
        replaced.Dispose()

        ClearCropFrame()
        CommitEdit()
        Return True
    End Function

    Private Shared Function ToEditableCopy(decoded As Image) As Bitmap
        Dim copy As New Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppArgb)
        Try
            Using g As Graphics = Graphics.FromImage(copy)
                g.CompositingMode = CompositingMode.SourceCopy
                g.DrawImage(decoded, 0, 0, decoded.Width, decoded.Height)
            End Using
        Catch
            copy.Dispose()
            Throw
        End Try
        Return copy
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        If _bitmap IsNot Nothing Then
            _bitmap.Dispose()
            _bitmap = Nothing
        End If
        _undoHistory.Dispose()
        DropBase()
        _keptOriginal?.Dispose()
        _keptOriginal = Nothing
        _loadPristine = Nothing
        _wholeChanges = Nothing
        _originalBytes = Nothing
    End Sub

End Class
#End If
