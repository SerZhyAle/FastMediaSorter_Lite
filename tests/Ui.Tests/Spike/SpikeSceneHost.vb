Option Strict On

Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Spike

Friend NotInheritable Class SpikeSceneHost

    Private Sub New()
    End Sub

    ''' <summary>Probes whether WPF's MIL RenderTargetBitmap actually rasterizes pixels in the current desktop session.
    ''' Returns False in disconnected RDP sessions (RenderCapability.Tier = 0) where RenderTargetBitmap writes all-zero pixels.</summary>
    Friend Shared Function CanRasterizeWpf() As Boolean
        Dim dv As New DrawingVisual()
        Using dc As DrawingContext = dv.RenderOpen()
            dc.DrawRectangle(Brushes.Red, Nothing, New Rect(0, 0, 8, 8))
        End Using
        Dim rtb As New RenderTargetBitmap(8, 8, 96.0, 96.0, PixelFormats.Pbgra32)
        rtb.Render(dv)
        Dim px(8 * 8 * 4 - 1) As Byte
        rtb.CopyPixels(px, 8 * 4, 0)
        ' Pixel (4,4) should be BGRA (0, 0, 255, 255)
        Dim off As Integer = (4 * 8 + 4) * 4
        Return px(off + 3) > 200 AndAlso px(off + 2) > 200
    End Function

    Friend Shared Function RenderElement(root As FrameworkElement, width As Double, height As Double, scalePercent As Integer) As RenderTargetBitmap
        Dim dpi As Double = 96.0 * (scalePercent / 100.0)
        Dim pxW As Integer = Math.Max(1, CInt(Math.Ceiling(width * (scalePercent / 100.0))))
        Dim pxH As Integer = Math.Max(1, CInt(Math.Ceiling(height * (scalePercent / 100.0))))

        ' Host the visual inside an off-screen HwndSource so WPF runs Loaded, DynamicResource lookup,
        ' template instantiation, and DataGrid virtualization, then detach before RenderTargetBitmap.Render.
        Dim p As New HwndSourceParameters("FmsUiKitOffscreen") With {
            .Width = pxW,
            .Height = pxH,
            .PositionX = -32000,
            .PositionY = -32000,
            .WindowStyle = &H80000000 ' WS_POPUP (invisible, not shown)
        }
        Using src As New HwndSource(p)
            src.RootVisual = root
            root.Measure(New Size(width, height))
            root.Arrange(New Rect(0, 0, width, height))
            root.UpdateLayout()
            Sta.PumpDispatcher()
            root.UpdateLayout()
            src.RootVisual = Nothing
        End Using

        Dim rtb As New RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32)
        rtb.Render(root)
        rtb.Freeze()
        Return rtb
    End Function

    Friend Shared Function RenderWindow(spec As WindowSpec, host As FixtureHost, width As Double, height As Double, scalePercent As Integer,
                                        Optional configure As Action(Of KitWindow, SpikeShell) = Nothing) As Tuple(Of KitWindow, RenderTargetBitmap)
        KitApp.EnsureForTest(host, New KitCatalog("fixture", New WindowSpec() {spec}, Array.Empty(Of DialogScene)()))
        SpikeWindows.EnsureSpikeResources()
        Dim win As New KitWindow(spec, host)
        Dim shell As SpikeShell = SpikeWindows.ShellOf(win)
        If configure IsNot Nothing Then configure.Invoke(win, shell)

        Dim content As FrameworkElement = TryCast(win.Content, FrameworkElement)
        If content Is Nothing Then content = win
        content.FlowDirection = win.FlowDirection
        If win.FontFamily IsNot Nothing Then
            System.Windows.Documents.TextElement.SetFontFamily(content, win.FontFamily)
        End If
        Dim bg As Brush = TryCast(Application.Current.TryFindResource("Theme.SurfaceWindow"), Brush)
        Dim fg As Brush = TryCast(Application.Current.TryFindResource("Theme.TextPrimary"), Brush)
        Dim container As New System.Windows.Controls.Border With {
            .Width = width,
            .Height = height,
            .Background = If(bg, Brushes.Black),
            .FlowDirection = win.FlowDirection,
            .UseLayoutRounding = True,
            .SnapsToDevicePixels = True
        }
        If fg IsNot Nothing Then System.Windows.Documents.TextElement.SetForeground(container, fg)
        TextOptions.SetTextFormattingMode(container, TextOptions.GetTextFormattingMode(win))
        win.Content = Nothing
        container.Child = content
        Dim bmp As RenderTargetBitmap = RenderElement(container, width, height, scalePercent)
        win.Content = content
        container.Child = Nothing
        Return Tuple.Create(win, bmp)
    End Function

    Friend Shared Function ShowAndCapture(win As Window, outputPath As String, width As Double, height As Double) As Boolean
        If Not Environment.UserInteractive Then Return False
        win.WindowStartupLocation = WindowStartupLocation.Manual
        win.Left = 40
        win.Top = 40
        win.Width = width
        win.Height = height
        win.ShowActivated = False
        win.Show()
        Try
            win.UpdateLayout()
            Sta.PumpDispatcher()
            Dim hwnd As IntPtr = New WindowInteropHelper(win).Handle
            If hwnd = IntPtr.Zero Then Return False
            Dim r As NativeRect
            If Not GetWindowRect(hwnd, r) Then Return False
            Dim w As Integer = r.Right - r.Left
            Dim h As Integer = r.Bottom - r.Top
            If w <= 0 OrElse h <= 0 Then Return False
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath))
            Using bmp As New System.Drawing.Bitmap(w, h)
                Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(bmp)
                    Dim hdc As IntPtr = g.GetHdc()
                    Try
                        If Not PrintWindow(hwnd, hdc, 2UI) Then PrintWindow(hwnd, hdc, 0UI)
                    Finally
                        g.ReleaseHdc(hdc)
                    End Try
                End Using
                bmp.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png)
            End Using
            Return True
        Finally
            win.Close()
        End Try
    End Function

    Friend Shared Sub SavePng(bmp As BitmapSource, outputPath As String)
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath))
        Dim enc As New PngBitmapEncoder()
        enc.Frames.Add(BitmapFrame.Create(bmp))
        Using fs As FileStream = File.Create(outputPath)
            enc.Save(fs)
        End Using
    End Sub

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef r As NativeRect) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function PrintWindow(hWnd As IntPtr, hdc As IntPtr, flags As UInteger) As Boolean
    End Function

End Class
