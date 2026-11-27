Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' A QR picture as bytes and a size, with no drawing type in it (ticket FMSWIN-0400, part 11-E1): the page that shows it
''' builds its own image from <see cref="Png"/>, the old package wizard builds a bitmap from the same bytes. Plain data.
''' </summary>
Friend NotInheritable Class QrCodeImage

    ''' <summary>The PNG file bytes the QR builder wrote.</summary>
    Friend ReadOnly Property Png As Byte()

    ''' <summary>The width (= height) of the picture in pixels, read from the PNG header; 0 when the bytes are not a PNG.</summary>
    Friend ReadOnly Property PixelSize As Integer

    Friend Sub New(png As Byte(), pixelSize As Integer)
        Me.Png = png
        Me.PixelSize = pixelSize
    End Sub

    ''' <summary>The picture of PNG bytes, or Nothing when there are none.</summary>
    Friend Shared Function FromPng(png As Byte()) As QrCodeImage
        If png Is Nothing OrElse png.Length = 0 Then Return Nothing
        Return New QrCodeImage(png, WidthOf(png))
    End Function

    ''' <summary>The IHDR width: bytes 16..19 of a PNG, big endian, after the 8-byte signature and the chunk header.</summary>
    Private Shared Function WidthOf(png As Byte()) As Integer
        If png.Length < 24 Then Return 0
        Dim signature As Byte() = {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA}
        For i As Integer = 0 To signature.Length - 1
            If png(i) <> signature(i) Then Return 0
        Next
        Dim width As Long = (CLng(png(16)) << 24) Or (CLng(png(17)) << 16) Or (CLng(png(18)) << 8) Or CLng(png(19))
        Return If(width > 0 AndAlso width <= Integer.MaxValue, CInt(width), 0)
    End Function

End Class
