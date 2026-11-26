Imports System.Runtime.InteropServices
Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging

Namespace Lists
    Friend NotInheritable Class ElevationMark
        Private Const ShieldIcon As Integer = 77
        Private Const IconSmall As UInteger = &H101UI
        Private Shared ReadOnly Images As New Dictionary(Of Integer, ImageSource)()

        Private Sub New()
        End Sub

        Friend Shared Function Image(pixelSize As Integer) As ImageSource
            pixelSize = Math.Clamp(pixelSize, 1, 256)
            SyncLock Images
                Dim cached As ImageSource = Nothing
                If Images.TryGetValue(pixelSize, cached) Then Return cached

                Dim info As New StockIconInfo With {.Size = CUInt(Marshal.SizeOf(Of StockIconInfo)())}
                If SHGetStockIconInfo(ShieldIcon, IconSmall, info) < 0 OrElse info.Handle = IntPtr.Zero Then Return Nothing
                Try
                    Dim imageSource = Imaging.CreateBitmapSourceFromHIcon(info.Handle, Int32Rect.Empty,
                                                                          BitmapSizeOptions.FromWidthAndHeight(pixelSize, pixelSize))
                    imageSource.Freeze()
                    Images.Add(pixelSize, imageSource)
                    Return imageSource
                Finally
                    DestroyIcon(info.Handle)
                End Try
            End SyncLock
        End Function

        <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
        Private Structure StockIconInfo
            Public Size As UInteger
            Public Handle As IntPtr
            Public SystemImageIndex As Integer
            Public IconIndex As Integer
            <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=260)>
            Public Path As String
        End Structure

        <DllImport("shell32.dll", ExactSpelling:=True)>
        Private Shared Function SHGetStockIconInfo(iconId As Integer, flags As UInteger,
                                                   ByRef info As StockIconInfo) As Integer
        End Function

        <DllImport("user32.dll", ExactSpelling:=True)>
        Private Shared Function DestroyIcon(icon As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function
    End Class
End Namespace
