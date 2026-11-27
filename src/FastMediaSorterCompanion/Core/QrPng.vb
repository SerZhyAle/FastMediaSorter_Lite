Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>The QR picture of a payload as PNG bytes (FMSWIN-0393 stage 16-A1b, M-15). The calls and the pixels per module are the
''' ones the live window drew with; the other two QRCoder callers (BroadcastConfigBuilder, ShareConfigBuilder) are not folded in.</summary>
Friend NotInheritable Class QrPng

    Private Sub New()
    End Sub

    Friend Shared Function Render(payload As String) As Byte()
        Using gen As New QRCoder.QRCodeGenerator()
            Using data As QRCoder.QRCodeData = gen.CreateQrCode(payload, QRCoder.QRCodeGenerator.ECCLevel.M)
                Dim png As New QRCoder.PngByteQRCode(data)
                Return png.GetGraphic(10)
            End Using
        End Using
    End Function

End Class
