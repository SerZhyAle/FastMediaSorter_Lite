#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Threading
Imports Xunit

''' <summary>
''' Unit coverage for slice 23-E: EditorSaveRules, EditorToolCatalog and EditorDocument.
''' </summary>
Public Class EditorRulesTests

    <Theory>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.None), True, False, True)>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.None), False, False, False)>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.None), True, True, False)>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.ReadOnlyAttribute), True, False, False)>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.InsideArchive), True, False, False)>
    <InlineData(CInt(ImageFileWriter.ReplaceRefusal.FormatNotWritable), True, False, False)>
    Public Sub CanSaveOver_requires_no_refusal_a_change_and_not_saving(refusalCode As Integer,
                                                                       changed As Boolean,
                                                                       saving As Boolean,
                                                                       expected As Boolean)
        Dim refusal As ImageFileWriter.ReplaceRefusal = CType(refusalCode, ImageFileWriter.ReplaceRefusal)
        Assert.Equal(expected, EditorSaveRules.CanSaveOver(refusal, changed, saving))
    End Sub

    <Fact>
    Public Sub SaveFilter_lists_only_writable_formats_with_preferred_first()
        Dim jpgFirst As String = EditorSaveRules.SaveFilter(".jpeg")
        Assert.StartsWith("JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg|", jpgFirst)
        Assert.Contains("PNG (*.png)|*.png", jpgFirst)
        Assert.Contains("BMP (*.bmp)|*.bmp", jpgFirst)
        Assert.Contains("TIFF (*.tiff)|*.tiff", jpgFirst)
        Assert.Contains("WebP (*.webp)|*.webp", jpgFirst)
        Assert.DoesNotContain("*.gif", jpgFirst, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("*.ico", jpgFirst, StringComparison.OrdinalIgnoreCase)

        Dim webpFirst As String = EditorSaveRules.SaveFilter(".webp")
        Assert.StartsWith("WebP (*.webp)|*.webp|", webpFirst)

        ' No duplicate JPEG entry when preferred is JPEG.
        Dim parts As String() = jpgFirst.Split("|"c)
        Assert.Equal(10, parts.Length)
    End Sub

    <Theory>
    <InlineData("photo.jpg", False, False, True)>
    <InlineData("photo.JPEG", False, False, True)>
    <InlineData("photo.jpg", True, False, False)>
    <InlineData("photo.jpg", False, True, False)>
    <InlineData("photo.png", False, False, False)>
    <InlineData("photo.webp", False, False, False)>
    Public Sub NeedsJpegConfirmation_applies_to_jpeg_only_and_respects_session_and_opt_out(targetPath As String,
                                                                                           alreadyConfirmed As Boolean,
                                                                                           confirmationsOff As Boolean,
                                                                                           expected As Boolean)
        Assert.Equal(expected, EditorSaveRules.NeedsJpegConfirmation(targetPath, alreadyConfirmed, confirmationsOff))
    End Sub

    <Fact>
    Public Sub Swatches_have_eight_distinct_non_empty_accessible_names()
        Assert.Equal(8, EditorToolCatalog.Swatches.Length)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For i As Integer = 0 To EditorToolCatalog.Swatches.Length - 1
            Dim name As String = EditorToolCatalog.SwatchName(i)
            Assert.False(String.IsNullOrWhiteSpace(name))
            Assert.True(seen.Add(name), $"Duplicate swatch name '{name}' at index {i}")
        Next
    End Sub

    <Fact>
    Public Sub EditorDocument_undo_after_rotate_restores_dimensions_and_bytes()
        Using source As New Bitmap(40, 20, PixelFormat.Format32bppArgb)
            source.SetPixel(2, 3, Color.FromArgb(255, 10, 20, 30))
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                Dim beforeBytes As Long = doc.SnapshotByteSize()
                Assert.Equal(EditorUndoStack.SnapshotBytes(40, 20), beforeBytes)
                Assert.False(doc.Changed)

                Dim err As String = Nothing
                Assert.True(doc.Rotate(clockwise:=True, errorMessage:=err))
                Assert.Null(err)
                Assert.Equal(20, doc.Width)
                Assert.Equal(40, doc.Height)
                Assert.True(doc.Changed)
                Assert.True(doc.CanUndo)

                Assert.True(doc.Undo())
                Assert.Equal(40, doc.Width)
                Assert.Equal(20, doc.Height)
                Assert.Equal(beforeBytes, doc.SnapshotByteSize())
                Assert.Equal(Color.FromArgb(255, 10, 20, 30), doc.Bitmap.GetPixel(2, 3))
                Assert.True(doc.CanRedo)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_flip_twice_is_identity()
        Using source As New Bitmap(12, 8, PixelFormat.Format32bppArgb)
            source.SetPixel(1, 2, Color.FromArgb(255, 200, 40, 80))
            source.SetPixel(10, 6, Color.FromArgb(255, 30, 150, 210))
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                Assert.True(doc.Flip(horizontal:=True))
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(10, 2))
                Assert.True(doc.Flip(horizontal:=True))
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(1, 2))
                Assert.Equal(Color.FromArgb(255, 30, 150, 210), doc.Bitmap.GetPixel(10, 6))

                Assert.True(doc.Flip(horizontal:=False))
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(1, 5))
                Assert.True(doc.Flip(horizontal:=False))
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(1, 2))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_crop_to_rectangle_gives_its_size_and_pixels()
        Using source As New Bitmap(50, 40, PixelFormat.Format32bppArgb)
            source.SetPixel(12, 7, Color.FromArgb(255, 11, 22, 33))
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                doc.SetCropFrame(New Rectangle(10, 5, 20, 15))
                Assert.True(doc.HasCropFrame)

                Dim err As String = Nothing
                Assert.True(doc.ApplyCrop(err))
                Assert.Null(err)
                Assert.False(doc.HasCropFrame)
                Assert.Equal(20, doc.Width)
                Assert.Equal(15, doc.Height)
                Assert.Equal(Color.FromArgb(255, 11, 22, 33), doc.Bitmap.GetPixel(2, 2))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_draw_shape_and_brush_push_undo_and_mark_changed()
        Using source As New Bitmap(32, 32, PixelFormat.Format32bppArgb)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                doc.CurrentColor = Color.Red
                doc.Thickness = 4
                doc.DrawShape(EditorTool.RectangleFilled, New Point(4, 4), New Point(14, 24), squared:=True)
                Assert.True(doc.Changed)
                Assert.Equal(1, doc.EditsMade)
                Assert.Equal(Color.Red.ToArgb(), doc.Bitmap.GetPixel(8, 8).ToArgb())
                ' Squared constrained 10x20 to 10x10 (y ends at 14), so (8, 20) stays untouched.
                Assert.NotEqual(Color.Red.ToArgb(), doc.Bitmap.GetPixel(8, 20).ToArgb())

                doc.CurrentColor = Color.Blue
                doc.DrawBrush(New Point() {New Point(20, 20), New Point(26, 20)})
                Assert.Equal(2, doc.EditsMade)
                Assert.Equal(Color.Blue.ToArgb(), doc.Bitmap.GetPixel(23, 20).ToArgb())
            End Using
        End Using
    End Sub

    ' ---------------------- half turn, colour adjustments, text and eraser (FMSWIN-0545) ----

    ''' <summary>A picture with two opaque pixels that tell the corners apart.</summary>
    Private Shared Function Marked(width As Integer, height As Integer) As Bitmap
        Dim source As New Bitmap(width, height, PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(source)
            g.Clear(Color.FromArgb(255, 90, 100, 110))
        End Using
        source.SetPixel(1, 2, Color.FromArgb(255, 200, 40, 80))
        source.SetPixel(width - 2, height - 3, Color.FromArgb(255, 30, 150, 210))
        Return source
    End Function

    <Fact>
    Public Sub EditorDocument_half_turn_is_one_step_and_undo_is_exact()
        Using source As Bitmap = Marked(30, 20)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                Assert.True(doc.RotateHalf())
                Assert.Equal(1, doc.EditsMade)
                Assert.Equal(1, doc.UndoCount)
                Assert.Equal(source.Size, doc.Bitmap.Size)
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(28, 17))

                Assert.True(doc.Undo())
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(1, 2))
                Assert.Equal(Color.FromArgb(255, 30, 150, 210), doc.Bitmap.GetPixel(28, 17))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_neutral_adjustment_adds_no_step_and_a_real_one_adds_exactly_one()
        Using source As Bitmap = Marked(16, 12)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                Assert.False(doc.ApplyAdjustment(New EditorAdjustment()))
                Assert.False(doc.Changed)
                Assert.False(doc.CanUndo)

                Assert.True(doc.ApplyAdjustment(New EditorAdjustment(brightness:=10)))
                Assert.Equal(1, doc.UndoCount)
                Assert.Equal(Color.FromArgb(255, 100, 110, 120), doc.Bitmap.GetPixel(5, 5))

                Assert.True(doc.Undo())
                Assert.Equal(Color.FromArgb(255, 90, 100, 110), doc.Bitmap.GetPixel(5, 5))
                Assert.True(doc.Redo())
                Assert.Equal(Color.FromArgb(255, 100, 110, 120), doc.Bitmap.GetPixel(5, 5))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_text_is_one_step_and_blank_text_adds_none()
        Using source As New Bitmap(120, 60, PixelFormat.Format32bppArgb)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                doc.CurrentColor = Color.Red
                Assert.False(doc.DrawText("  ", New Point(10, 10), 30))
                Assert.False(doc.CanUndo)

                Assert.True(doc.DrawText("HHH", New Point(10, 10), 30))
                Assert.Equal(1, doc.UndoCount)
                Assert.True(doc.Changed)
                Assert.True(doc.Undo())
                For x As Integer = 0 To 119
                    Assert.Equal(0, CInt(doc.Bitmap.GetPixel(x, 25).A))
                Next
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_eraser_removes_drawings_and_shows_the_changed_picture_underneath()
        Using source As Bitmap = Marked(40, 30)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                doc.CurrentColor = Color.Black
                doc.Thickness = 6
                doc.DrawBrush(New Point() {New Point(1, 2), New Point(12, 2)})
                Assert.True(doc.RotateHalf())
                Assert.True(doc.ApplyAdjustment(New EditorAdjustment(filter:=EditorColorFilter.Negative)))
                Dim steps As Integer = doc.UndoCount

                ' The marked pixel (1, 2) sits at (38, 27) after the half turn, under the turned stroke.
                Dim stroke As Point() = {New Point(30, 27), New Point(38, 27)}
                Assert.True(doc.EraseStroke(stroke))
                Assert.Equal(steps + 1, doc.UndoCount)
                Assert.Equal(Color.FromArgb(255, 55, 215, 175), doc.Bitmap.GetPixel(38, 27))
                For y As Integer = 0 To doc.Height - 1
                    For x As Integer = 0 To doc.Width - 1
                        Assert.Equal(255, CInt(doc.Bitmap.GetPixel(x, y).A))
                    Next
                Next

                ' Nothing was drawn here, so the stroke changes nothing and adds no step.
                Assert.False(doc.EraseStroke(New Point() {New Point(5, 5), New Point(9, 5)}))
                Assert.Equal(steps + 1, doc.UndoCount)

                Assert.True(doc.Undo())
                Assert.NotEqual(Color.FromArgb(255, 55, 215, 175), doc.Bitmap.GetPixel(38, 27))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub EditorDocument_eraser_follows_the_history_back_through_a_crop()
        Using source As Bitmap = Marked(40, 30)
            Using doc As EditorDocument = EditorDocument.FromBitmap(source, "sample.png")
                doc.CurrentColor = Color.Black
                doc.Thickness = 4
                doc.SetCropFrame(New Rectangle(0, 0, 20, 20))
                Assert.True(doc.ApplyCrop())
                Assert.Equal(New Size(20, 20), doc.BasePicture().Size)
                Assert.True(doc.Undo())
                Assert.Equal(New Size(40, 30), doc.BasePicture().Size)

                doc.DrawBrush(New Point() {New Point(1, 2), New Point(8, 2)})
                Assert.True(doc.EraseStroke(New Point() {New Point(0, 2), New Point(10, 2)}))
                Assert.Equal(Color.FromArgb(255, 200, 40, 80), doc.Bitmap.GetPixel(1, 2))
            End Using
        End Using
    End Sub

    <Theory>
    <InlineData(CInt(EditorTool.Text), "T")>
    <InlineData(CInt(EditorTool.Eraser), "E")>
    Public Sub Text_and_eraser_have_a_key_and_a_name_and_are_not_shapes(toolCode As Integer, key As String)
        Dim tool As EditorTool = CType(toolCode, EditorTool)
        Assert.Equal(key, EditorToolCatalog.KeyOf(tool))
        Assert.False(String.IsNullOrWhiteSpace(EditorToolCatalog.Name(tool)))
        Assert.Contains(key, EditorToolCatalog.Hint(tool))
        Assert.False(EditorToolCatalog.IsShape(tool))
        Assert.True(EditorToolCatalog.IsShape(EditorTool.EllipseFilled))
    End Sub

End Class
#End If
