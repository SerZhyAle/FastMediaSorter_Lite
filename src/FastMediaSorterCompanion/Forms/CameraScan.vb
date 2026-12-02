Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>
''' The one entry point of the camera scan (ticket FMSWIN-0400, part 11-E2; FMSWIN-0471 D6 camera-scan)
''' and the WinForms/kit QR zoom bridge (slice 10-E2, D8 qr-zoom). A caller hands in the window the dialog
''' stands over; which window implements it is known only here. The decoded camera text is a secret holder:
''' it is returned, never logged or kept.
''' </summary>
Friend NotInheritable Class CameraScan

    Private Sub New()
    End Sub

    ''' <summary>Opens the kit D6 camera scan modally over <paramref name="owner"/> (a window handle; zero leaves
    ''' the choice of the owner to the system) and returns what the camera read, or Nothing when closed without a code.</summary>
    Friend Shared Function Show(owner As IntPtr) As String
        Return CameraScanDialog.Show(owner)
    End Function

    ''' <summary>Opens the kit D8 QR zoom dialog over a kit owner handle (kept outside Ui/ for scan S3).</summary>
    Friend Shared Sub ShowQrZoom(owner As IntPtr, image As QrCodeImage, baseName As String)
        If image Is Nothing OrElse image.Png Is Nothing OrElse image.Png.Length = 0 Then Return
        QrZoomDialog.ShowPng(owner, Localization.T("QR-код для телефона"), image.Png, baseName, carriesAccess:=True)
    End Sub

    ''' <summary>Opens the kit D8 QR zoom dialog over a WinForms owner (slice 10-E2).</summary>
    Friend Shared Sub ShowQrZoom(owner As Form, subject As String, image As Image,
                                 Optional baseName As String = Nothing, Optional carriesAccess As Boolean = True)
        If image Is Nothing Then Return
        Dim handle As IntPtr = If(owner IsNot Nothing AndAlso owner.Visible AndAlso owner.IsHandleCreated,
                                  owner.Handle, IntPtr.Zero)
        QrZoomDialog.Show(handle, subject, image, baseName, carriesAccess)
    End Sub

    ''' <summary>Copies plain text to the clipboard using the shared retry helper (kept outside Ui/ for scan S3).</summary>
    Friend Shared Function CopyPlainText(text As String) As Boolean
        If String.IsNullOrEmpty(text) Then Return False
        Return SecureClipboard.TrySetDataObject(New DataObject(DataFormats.UnicodeText, text))
    End Function

End Class
