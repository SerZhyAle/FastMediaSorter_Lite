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

End Class
#End If
