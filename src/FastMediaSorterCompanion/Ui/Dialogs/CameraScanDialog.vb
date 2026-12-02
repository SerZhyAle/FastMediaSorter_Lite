Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model

''' <summary>D6 camera-scan (FMSWIN-0471, coverage gap G-3): live camera preview over PickerKind.LivePreview,
''' decoding QR codes through QrCodeDecoder and closing once a code is read.</summary>
Friend NotInheritable Class CameraScanDialog

    Private Sub New()
    End Sub

    Friend Shared Function Spec(startPreview As Func(Of ILivePreviewSink, IDisposable),
                                Optional statusText As String = Nothing) As PickerDialog
        Return New PickerDialog("camera-scan", Localization.T("Сканирование QR-кода камерой"), PickerKind.LivePreview) With {
            .Width = DialogWidth.Medium,
            .StatusText = If(statusText, Localization.T("Наведите камеру на QR-код телефона")),
            .PreviewName = Localization.T("Сканирование QR-кода камерой"),
            .HelpSurface = "camera-scan",
            .StartPreview = startPreview}
    End Function

    ''' <summary>Opens the camera scanner modally over <paramref name="ownerHandle"/> and returns the decoded text,
    ''' or Nothing when cancelled or closed without a code. The text is never logged.</summary>
    Friend Shared Function Show(ownerHandle As IntPtr) As String
        KitWindows.EnsureApp()
        Dim outcome As DialogOutcome = KitDialogs.Show(ownerHandle, Spec(AddressOf StartCameraPreview))
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return Nothing
        Return If(String.IsNullOrEmpty(outcome.Picked), Nothing, outcome.Picked)
    End Function

    Private Shared Function StartCameraPreview(sink As ILivePreviewSink) As IDisposable
        Dim session As New CameraScanSession(sink)
        session.Start()
        Return session
    End Function

    ''' <summary>Builds a frozen WPF frame from a 32-bit BGRA camera buffer; Nothing on invalid dimensions.</summary>
    Friend Shared Function FrameToImageSource(frame As LiveVideoFrame) As ImageSource
        If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.Width <= 0 OrElse frame.Height <= 0 Then Return Nothing
        Dim stride As Integer = frame.Width * 4
        If frame.Pixels.Length < stride * frame.Height Then Return Nothing
        Dim source = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, Nothing, frame.Pixels, stride)
        source.Freeze()
        Return source
    End Function

    Private NotInheritable Class CameraScanSession
        Implements IDisposable

        Private ReadOnly _sink As ILivePreviewSink
        Private _camera As CameraCaptureSource
        Private _lastScanTicks As Long
        Private _found As Boolean
        Private _stopping As Boolean

        Friend Sub New(sink As ILivePreviewSink)
            _sink = sink
        End Sub

        Friend Sub Start()
            Dim cameras = CameraCaptureSource.EnumerateCameras()
            If cameras Is Nothing OrElse cameras.Count = 0 Then
                _sink.SetStatus(Localization.T("Камера недоступна"), Tone.Warning)
                Return
            End If

            _camera = New CameraCaptureSource(0, -1)
            Dim reason As String = ""
            If Not _camera.Start(AddressOf OnVideoFrame, reason) Then
                _sink.SetStatus(Localization.TF("{0}: {1}", Localization.T("Камера недоступна"), reason), Tone.Danger)
            End If
        End Sub

        Private Sub OnVideoFrame(frame As LiveVideoFrame)
            If _found OrElse _stopping Then Return
            If frame Is Nothing OrElse frame.Pixels Is Nothing OrElse frame.Width <= 0 OrElse frame.Height <= 0 Then Return

            Dim now As Long = Environment.TickCount64
            If now - _lastScanTicks < 150 Then Return
            _lastScanTicks = now

            Try
                Dim preview As ImageSource = FrameToImageSource(frame)
                If preview IsNot Nothing AndAlso Not _found AndAlso Not _stopping Then
                    _sink.SetFrame(preview)
                End If

                Using bmp As New Bitmap(frame.Width, frame.Height, Global.System.Drawing.Imaging.PixelFormat.Format32bppRgb)
                    Dim data As BitmapData = bmp.LockBits(
                        New Rectangle(0, 0, frame.Width, frame.Height),
                        ImageLockMode.WriteOnly,
                        Global.System.Drawing.Imaging.PixelFormat.Format32bppRgb)
                    Try
                        Marshal.Copy(frame.Pixels, 0, data.Scan0, Math.Min(frame.Pixels.Length, data.Stride * frame.Height))
                    Finally
                        bmp.UnlockBits(data)
                    End Try

                    Dim qr As QrDecodeResult = QrCodeDecoder.DecodeBitmap(bmp)
                    If qr.Succeeded AndAlso Not _stopping Then
                        _found = True
                        _sink.SetStatus(Localization.T("Код получен"), Tone.Ok)
                        _sink.Complete(qr.Text)
                    End If
                End Using
            Catch
            End Try
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _stopping = True
            Dim cam As CameraCaptureSource = _camera
            _camera = Nothing
            If cam IsNot Nothing Then
                Try
                    cam.Stop()
                Catch
                End Try
            End If
        End Sub
    End Class

End Class
