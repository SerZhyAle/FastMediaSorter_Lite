Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows.Media
Imports System.Windows.Media.Imaging

Namespace Probe

    Friend NotInheritable Class RenderCheck

        Private Sub New()
        End Sub

        ''' <summary>Nothing when the picture is good; else "blank render" or "size 400x300, expected 964x601".</summary>
        Friend Shared Function Refusal(bitmap As BitmapSource, expectedWidth As Integer, expectedHeight As Integer) As String
            If bitmap Is Nothing Then Return "blank render"
            If expectedWidth > 0 AndAlso expectedHeight > 0 Then
                If bitmap.PixelWidth <> expectedWidth OrElse bitmap.PixelHeight <> expectedHeight Then
                    Return String.Format(CultureInfo.InvariantCulture,
                        "size {0}x{1}, expected {2}x{3}",
                        bitmap.PixelWidth, bitmap.PixelHeight, expectedWidth, expectedHeight)
                End If
            End If
            If DistinctColours(bitmap, 2) < 2 Then
                Return "blank render"
            End If
            Return Nothing
        End Function

        ''' <summary>Distinct colours among the pixels of every fourth row and column, counted up to limit.</summary>
        Friend Shared Function DistinctColours(bitmap As BitmapSource, limit As Integer) As Integer
            If bitmap Is Nothing OrElse limit <= 0 Then Return 0
            Dim w As Integer = bitmap.PixelWidth
            Dim h As Integer = bitmap.PixelHeight
            If w <= 0 OrElse h <= 0 Then Return 0

            Dim src As BitmapSource = bitmap
            If src.Format <> PixelFormats.Pbgra32 AndAlso src.Format <> PixelFormats.Bgra32 Then
                src = New FormatConvertedBitmap(src, PixelFormats.Pbgra32, Nothing, 0.0)
            End If

            Dim stride As Integer = w * 4
            Dim pixels(stride * h - 1) As Byte
            src.CopyPixels(pixels, stride, 0)

            Dim seen As New HashSet(Of Integer)()
            For y As Integer = 0 To h - 1 Step 4
                Dim rowOff As Integer = y * stride
                For x As Integer = 0 To w - 1 Step 4
                    Dim off As Integer = rowOff + (x * 4)
                    Dim argb As Integer = CInt(pixels(off)) Or
                                          (CInt(pixels(off + 1)) << 8) Or
                                          (CInt(pixels(off + 2)) << 16) Or
                                          (CInt(pixels(off + 3)) << 24)
                    If seen.Add(argb) AndAlso seen.Count >= limit Then
                        Return seen.Count
                    End If
                Next
            Next
            Return seen.Count
        End Function

    End Class

End Namespace
