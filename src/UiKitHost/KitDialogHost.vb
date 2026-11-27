#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model

''' <summary>Shows a kit dialog owned by a WinForms window from any thread.</summary>
Friend NotInheritable Class KitDialogHost

    Private Const GaRoot As UInteger = 2UI

    Friend Shared Property UiContext As SynchronizationContext

    Shared Sub New()
        KitDialogs.QrProvider = AddressOf RenderQrImage
    End Sub

    Private Sub New()
    End Sub

    Private Shared Function RenderQrImage(text As String, edge As Integer) As ImageSource
        If String.IsNullOrEmpty(text) Then Return Nothing
        Dim pixelsPerModule As Integer = Math.Max(1, edge \ 41)
        Using generator As New QRCoder.QRCodeGenerator()
            Using data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M)
                Using png As New QRCoder.PngByteQRCode(data)
                    Dim bytes As Byte() = png.GetGraphic(pixelsPerModule)
                    Using ms As New MemoryStream(bytes)
                        Dim bmp As New BitmapImage()
                        bmp.BeginInit()
                        bmp.CacheOption = BitmapCacheOption.OnLoad
                        bmp.StreamSource = ms
                        bmp.EndInit()
                        bmp.Freeze()
                        Return bmp
                    End Using
                End Using
            End Using
        End Using
    End Function

    ''' <summary>Shows a kit dialog owned by a WinForms window from any thread. owner = Nothing or a window
    ''' without a handle = ownerless. Calls KitWindows.EnsureApp first.</summary>
    Friend Shared Function Show(owner As IWin32Window, spec As DialogSpec) As DialogOutcome
        If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))

        Dim cur = SynchronizationContext.Current
        If TypeOf cur Is WindowsFormsSynchronizationContext Then
            If UiContext Is Nothing Then UiContext = cur
            Return ShowOnUiThread(owner, spec)
        End If

        Dim targetContext = UiContext
        If targetContext Is Nothing Then
            Throw New InvalidOperationException("KitDialogHost.Show called off the UI thread before UiContext was established for dialog '" & spec.Id & "'.")
        End If

        Dim outcome As DialogOutcome = Nothing
        Dim capturedError As Exception = Nothing
        targetContext.Send(
            Sub(unused)
                Try
                    outcome = ShowOnUiThread(owner, spec)
                Catch ex As Exception
                    capturedError = ex
                End Try
            End Sub, Nothing)
        If capturedError IsNot Nothing Then Throw capturedError
        Return outcome
    End Function

    Private Shared Function ShowOnUiThread(owner As IWin32Window, spec As DialogSpec) As DialogOutcome
        KitWindows.EnsureApp()
        Dim handle As IntPtr = IntPtr.Zero
        If owner IsNot Nothing AndAlso owner.Handle <> IntPtr.Zero Then
            Dim root As IntPtr = GetAncestor(owner.Handle, GaRoot)
            handle = If(root <> IntPtr.Zero, root, owner.Handle)
        End If
        Return KitDialogs.Show(handle, spec)
    End Function

    <DllImport("user32.dll", ExactSpelling:=True)>
    Private Shared Function GetAncestor(hWnd As IntPtr, gaFlags As UInteger) As IntPtr
    End Function

End Class
#End If
