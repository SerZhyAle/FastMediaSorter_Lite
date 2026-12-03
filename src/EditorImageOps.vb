#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Drawing.Text
Imports System.Runtime.InteropServices

''' <summary>Preset colour filters of the adjustment panel (<c>IMAGE-EDITOR</c> 2.1 rule 2).</summary>
Friend Enum EditorColorFilter
    None = 0
    Grayscale
    Sepia
    Negative
End Enum

''' <summary>
''' One set of colour adjustment values. Brightness (-100..+100) shifts every channel; contrast and
''' saturation are percentages 0..200 where 100 leaves the picture alone. A class rather than a structure,
''' because a structure's zero default would mean "no contrast at all".
''' </summary>
Friend NotInheritable Class EditorAdjustment

    Friend Const Min_Brightness As Integer = -100
    Friend Const Max_Brightness As Integer = 100
    Friend Const Neutral_Percent As Integer = 100
    Friend Const Max_Percent As Integer = 200

    Friend Shared ReadOnly Neutral As New EditorAdjustment()

    Friend Sub New(Optional brightness As Integer = 0,
                   Optional contrastPercent As Integer = Neutral_Percent,
                   Optional saturationPercent As Integer = Neutral_Percent,
                   Optional filter As EditorColorFilter = EditorColorFilter.None)
        Me.Brightness = Math.Max(Min_Brightness, Math.Min(Max_Brightness, brightness))
        Me.ContrastPercent = Math.Max(0, Math.Min(Max_Percent, contrastPercent))
        Me.SaturationPercent = Math.Max(0, Math.Min(Max_Percent, saturationPercent))
        Me.Filter = filter
    End Sub

    Friend ReadOnly Property Brightness As Integer
    Friend ReadOnly Property ContrastPercent As Integer
    Friend ReadOnly Property SaturationPercent As Integer
    Friend ReadOnly Property Filter As EditorColorFilter

    Friend ReadOnly Property IsNeutral As Boolean
        Get
            Return Brightness = 0 AndAlso ContrastPercent = Neutral_Percent AndAlso
                   SaturationPercent = Neutral_Percent AndAlso Filter = EditorColorFilter.None
        End Get
    End Property

    Friend Function WithBrightness(value As Integer) As EditorAdjustment
        Return New EditorAdjustment(value, ContrastPercent, SaturationPercent, Filter)
    End Function

    Friend Function WithContrast(percent As Integer) As EditorAdjustment
        Return New EditorAdjustment(Brightness, percent, SaturationPercent, Filter)
    End Function

    Friend Function WithSaturation(percent As Integer) As EditorAdjustment
        Return New EditorAdjustment(Brightness, ContrastPercent, percent, Filter)
    End Function

    Friend Function WithFilter(value As EditorColorFilter) As EditorAdjustment
        Return New EditorAdjustment(Brightness, ContrastPercent, SaturationPercent, value)
    End Function

End Class

''' <summary>
''' The editor's pure picture operations (SPECIFICATION_IMAGE_EDITOR_DOTNET10.md §6.1,
''' ticket 126 Ф-3): the crop that changes the picture's SIZE, the turns and flips that
''' re-address it, the colour adjustments, the text and the eraser (FMSWIN-0545).
'''
''' They are here rather than inside the window for the reason <see cref="EditorGeometry"/> is:
''' "the kept pixels arrive unchanged, at the right offset" is a claim a test can check
''' exactly and an eye cannot. A crop off by one pixel, or resampled through the default
''' interpolation, looks perfectly fine on screen and is only found later, in the file.
'''
''' Modern-only, like the editor.
''' </summary>
Friend Module EditorImageOps

    Friend Const Min_Text_Size As Integer = 8
    Friend Const Max_Text_Size As Integer = 400
    Private Const Text_Font_Family As String = "Arial"

    ' The luminance weights and the middle grey of the Android implementation of the same functions.
    Private Const Luma_Red As Single = 0.213F
    Private Const Luma_Green As Single = 0.715F
    Private Const Luma_Blue As Single = 0.072F
    Private Const Middle_Grey As Single = 127.5F

    ''' <summary>
    ''' A new bitmap holding exactly <paramref name="rect"/> of <paramref name="source"/>.
    '''
    ''' Three deliberate choices, each of which is a way this can go subtly wrong:
    ''' <list type="bullet">
    ''' <item>32bppArgb always, like the editor's own surface - an indexed source would
    ''' otherwise produce an indexed crop, and Graphics.FromImage refuses those, so the
    ''' next brush stroke would throw.</item>
    ''' <item><see cref="Graphics.DrawImageUnscaled"/> at a NEGATIVE offset rather than the
    ''' source-rectangle overload: nothing is scaled, so no interpolation mode and no pixel
    ''' offset convention can shift the result by half a pixel. What falls outside the new
    ''' bitmap is simply not drawn.</item>
    ''' <item>SourceCopy, so the pixels are written rather than blended onto the transparent
    ''' surface underneath - a semi-transparent PNG would otherwise come back darker.</item>
    ''' </list>
    ''' </summary>
    Friend Function CropTo(source As Bitmap, rect As Rectangle) As Bitmap
        If source Is Nothing Then Return Nothing

        Dim area As Rectangle = EditorGeometry.ClampCropRect(rect, source.Size)
        If area.Width <= 0 OrElse area.Height <= 0 Then Return Nothing

        Dim cropped As New Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb)
        Try
            Using g As Graphics = Graphics.FromImage(cropped)
                g.CompositingMode = CompositingMode.SourceCopy
                g.DrawImageUnscaled(source, -area.Left, -area.Top)
            End Using
        Catch
            cropped.Dispose()
            Throw
        End Try

        Return cropped
    End Function

    ''' <summary>
    ''' The picture turned by exactly 90 degrees (126 Ф-3). The rotation is a whole copy
    ''' rotated in one step - <see cref="Bitmap.RotateFlip"/> on a copy of the source, so
    ''' the caller's bitmap stays intact as the undo snapshot and the W/H swap is exact:
    ''' no interpolation runs at a right angle, and what lands in the file is the same
    ''' pixels, re-addressed.
    '''
    ''' The EXIF <c>Orientation</c> rule of the encoder is untouched (126 Q126-3): the
    ''' policy describes the pixels the writer is handed, whatever turn they took here.
    ''' </summary>
    Friend Function Rotate90(source As Bitmap, clockwise As Boolean) As Bitmap
        If source Is Nothing Then Return Nothing

        Dim turned As New Bitmap(source)
        Try
            turned.RotateFlip(If(clockwise, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone))
            Return turned
        Catch
            turned.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>
    ''' The picture mirrored (126 Ф-3): <paramref name="horizontal"/> is a reflection in a
    ''' VERTICAL axis - left and right swap, which is what "flip horizontally" means -
    ''' and False is a reflection in a horizontal one. A copy, like <see cref="Rotate90"/>,
    ''' so the undo step is the unmirrored original.
    ''' </summary>
    Friend Function Mirror(source As Bitmap, horizontal As Boolean) As Bitmap
        If source Is Nothing Then Return Nothing

        Dim mirrored As New Bitmap(source)
        Try
            mirrored.RotateFlip(If(horizontal, RotateFlipType.RotateNoneFlipX, RotateFlipType.RotateNoneFlipY))
            Return mirrored
        Catch
            mirrored.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>The picture turned by 180 degrees in one step: every pixel re-addressed, none resampled.</summary>
    Friend Function Rotate180(source As Bitmap) As Bitmap
        If source Is Nothing Then Return Nothing

        Dim turned As New Bitmap(source)
        Try
            turned.RotateFlip(RotateFlipType.Rotate180FlipNone)
            Return turned
        Catch
            turned.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>
    ''' A new picture with the colour values applied: brightness, then contrast around the middle grey, then
    ''' saturation, composed without intermediate clamping, and the preset filter over the clamped result.
    ''' Alpha is copied unchanged.
    ''' </summary>
    Friend Function Adjust(source As Bitmap, values As EditorAdjustment) As Bitmap
        If source Is Nothing OrElse values Is Nothing Then Return Nothing

        Dim result As New Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb)
        Try
            Dim area As New Rectangle(0, 0, source.Width, source.Height)
            Dim input As BitmapData = source.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Try
                Dim output As BitmapData = result.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
                Try
                    Dim row(source.Width * 4 - 1) As Byte
                    For y As Integer = 0 To source.Height - 1
                        Marshal.Copy(IntPtr.Add(input.Scan0, y * input.Stride), row, 0, row.Length)
                        AdjustRow(row, values)
                        Marshal.Copy(row, 0, IntPtr.Add(output.Scan0, y * output.Stride), row.Length)
                    Next
                Finally
                    result.UnlockBits(output)
                End Try
            Finally
                source.UnlockBits(input)
            End Try
        Catch
            result.Dispose()
            Throw
        End Try
        Return result
    End Function

    ''' <summary>A copy no longer than <paramref name="maxSide"/> on its longer side, for a preview that has to
    ''' follow a slider; a picture already that small comes back at its own size.</summary>
    Friend Function ReducedCopy(source As Bitmap, maxSide As Integer) As Bitmap
        If source Is Nothing Then Return Nothing

        Dim longer As Integer = Math.Max(source.Width, source.Height)
        If maxSide <= 0 OrElse longer <= maxSide Then Return New Bitmap(source)

        Dim ratio As Double = maxSide / CDbl(longer)
        Dim reduced As New Bitmap(Math.Max(1, CInt(Math.Round(source.Width * ratio))),
                                  Math.Max(1, CInt(Math.Round(source.Height * ratio))),
                                  PixelFormat.Format32bppArgb)
        Try
            Using g As Graphics = Graphics.FromImage(reduced)
                g.CompositingMode = CompositingMode.SourceCopy
                g.InterpolationMode = InterpolationMode.HighQualityBilinear
                g.PixelOffsetMode = PixelOffsetMode.Half
                Using edges As New ImageAttributes()
                    edges.SetWrapMode(WrapMode.TileFlipXY)
                    g.DrawImage(source, New Rectangle(0, 0, reduced.Width, reduced.Height),
                                0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges)
                End Using
            End Using
        Catch
            reduced.Dispose()
            Throw
        End Try
        Return reduced
    End Function

    ''' <summary>The text size offered first: a twenty-fifth of the picture height, never below 12 pixels.</summary>
    Friend Function DefaultTextSize(imageHeight As Integer) As Integer
        Return Math.Min(Max_Text_Size, Math.Max(12, imageHeight \ 25))
    End Function

    ''' <summary>One line of text with its top left corner at <paramref name="origin"/>; the size is in picture pixels.</summary>
    Friend Sub DrawText(target As Bitmap, text As String, origin As Point, color As Color, size As Integer)
        If target Is Nothing OrElse String.IsNullOrWhiteSpace(text) Then Return
        Dim clamped As Integer = Math.Max(Min_Text_Size, Math.Min(Max_Text_Size, size))
        Using g As Graphics = Graphics.FromImage(target)
            g.TextRenderingHint = TextRenderingHint.AntiAlias
            Using face As New Font(Text_Font_Family, CSng(clamped), FontStyle.Regular, GraphicsUnit.Pixel)
                Using ink As New SolidBrush(color)
                    Using layout As New StringFormat(StringFormat.GenericTypographic)
                        g.DrawString(text, face, ink, New PointF(origin.X, origin.Y), layout)
                    End Using
                End Using
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' One eraser stroke: every pixel of <paramref name="target"/> under it takes the value of the same pixel of
    ''' <paramref name="basePicture"/>, the picture without drawings. Pixels are copied, never blended, so an
    ''' untouched pixel stays bit for bit and nothing becomes transparent that the base picture holds opaque.
    ''' Returns True when a covered pixel differs; with <paramref name="apply"/> False nothing is written.
    ''' </summary>
    Friend Function RestoreStroke(target As Bitmap, basePicture As Bitmap, points As IReadOnlyList(Of Point),
                                  width As Integer, apply As Boolean) As Boolean
        If target Is Nothing OrElse basePicture Is Nothing OrElse points Is Nothing OrElse points.Count = 0 Then Return False
        If target.Size <> basePicture.Size Then Return False

        Dim bounds As Rectangle = StrokeBounds(points, width, target.Size)
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return False

        Using mask As New Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb)
            Using g As Graphics = Graphics.FromImage(mask)
                g.TranslateTransform(-bounds.X, -bounds.Y)
                EditorDocument.PaintBrush(g, points, Color.White, width)
            End Using
            Return CopyCovered(basePicture, target, mask, bounds, apply)
        End Using
    End Function

    Private Function StrokeBounds(points As IReadOnlyList(Of Point), width As Integer, size As Size) As Rectangle
        Dim left As Integer = points(0).X
        Dim top As Integer = points(0).Y
        Dim right As Integer = left
        Dim bottom As Integer = top
        For i As Integer = 1 To points.Count - 1
            left = Math.Min(left, points(i).X)
            top = Math.Min(top, points(i).Y)
            right = Math.Max(right, points(i).X)
            bottom = Math.Max(bottom, points(i).Y)
        Next
        Dim reach As Integer = width \ 2 + 2
        Dim bounds As Rectangle = Rectangle.FromLTRB(left - reach, top - reach, right + reach + 1, bottom + reach + 1)
        Return Rectangle.Intersect(bounds, New Rectangle(Point.Empty, size))
    End Function

    Private Function CopyCovered(source As Bitmap, target As Bitmap, mask As Bitmap, bounds As Rectangle,
                                 apply As Boolean) As Boolean
        Dim differs As Boolean = False
        Dim fromData As BitmapData = source.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            Dim toData As BitmapData = target.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb)
            Try
                Dim maskData As BitmapData = mask.LockBits(New Rectangle(0, 0, bounds.Width, bounds.Height),
                                                           ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
                Try
                    Dim length As Integer = bounds.Width * 4
                    Dim kept(length - 1) As Byte
                    Dim current(length - 1) As Byte
                    Dim covered(length - 1) As Byte
                    For y As Integer = 0 To bounds.Height - 1
                        Marshal.Copy(IntPtr.Add(fromData.Scan0, y * fromData.Stride), kept, 0, length)
                        Marshal.Copy(IntPtr.Add(toData.Scan0, y * toData.Stride), current, 0, length)
                        Marshal.Copy(IntPtr.Add(maskData.Scan0, y * maskData.Stride), covered, 0, length)
                        Dim rowChanged As Boolean = False
                        For i As Integer = 0 To length - 4 Step 4
                            If covered(i + 3) = 0 Then Continue For
                            If current(i) = kept(i) AndAlso current(i + 1) = kept(i + 1) AndAlso
                               current(i + 2) = kept(i + 2) AndAlso current(i + 3) = kept(i + 3) Then Continue For
                            Buffer.BlockCopy(kept, i, current, i, 4)
                            rowChanged = True
                        Next
                        If rowChanged Then
                            differs = True
                            If apply Then Marshal.Copy(current, 0, IntPtr.Add(toData.Scan0, y * toData.Stride), length)
                        End If
                    Next
                Finally
                    mask.UnlockBits(maskData)
                End Try
            Finally
                target.UnlockBits(toData)
            End Try
        Finally
            source.UnlockBits(fromData)
        End Try
        Return differs
    End Function

    ''' <summary>One row of 32bppArgb pixels in memory order (blue, green, red, alpha).</summary>
    Private Sub AdjustRow(row As Byte(), values As EditorAdjustment)
        Dim shift As Single = values.Brightness
        Dim contrast As Single = values.ContrastPercent / 100.0F
        Dim pivot As Single = (1.0F - contrast) * Middle_Grey
        Dim saturation As Single = values.SaturationPercent / 100.0F

        For i As Integer = 0 To row.Length - 4 Step 4
            Dim blue As Single = (row(i) + shift) * contrast + pivot
            Dim green As Single = (row(i + 1) + shift) * contrast + pivot
            Dim red As Single = (row(i + 2) + shift) * contrast + pivot

            Dim luma As Single = Luma_Red * red + Luma_Green * green + Luma_Blue * blue
            red = Clamped(luma + (red - luma) * saturation)
            green = Clamped(luma + (green - luma) * saturation)
            blue = Clamped(luma + (blue - luma) * saturation)

            Select Case values.Filter
                Case EditorColorFilter.Grayscale
                    Dim grey As Single = Luma_Red * red + Luma_Green * green + Luma_Blue * blue
                    red = grey
                    green = grey
                    blue = grey
                Case EditorColorFilter.Sepia
                    Dim sepiaRed As Single = 0.393F * red + 0.769F * green + 0.189F * blue
                    Dim sepiaGreen As Single = 0.349F * red + 0.686F * green + 0.168F * blue
                    Dim sepiaBlue As Single = 0.272F * red + 0.534F * green + 0.131F * blue
                    red = Clamped(sepiaRed)
                    green = Clamped(sepiaGreen)
                    blue = Clamped(sepiaBlue)
                Case EditorColorFilter.Negative
                    red = 255.0F - red
                    green = 255.0F - green
                    blue = 255.0F - blue
            End Select

            row(i) = ToByte(blue)
            row(i + 1) = ToByte(green)
            row(i + 2) = ToByte(red)
        Next
    End Sub

    Private Function Clamped(value As Single) As Single
        If value <= 0.0F Then Return 0.0F
        If value >= 255.0F Then Return 255.0F
        Return value
    End Function

    Private Function ToByte(value As Single) As Byte
        Return CByte(Math.Floor(Clamped(value) + 0.5F))
    End Function

End Module
#End If
