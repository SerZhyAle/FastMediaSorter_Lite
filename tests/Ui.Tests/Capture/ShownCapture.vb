Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Xunit

<Collection("UiSerial")>
Public Class ShownCapture

    Friend Const Method As String = "Shown kit window; PrintWindow by process-owned HWND"

    ''' <summary>Runs only for a request with "shown": true; otherwise does nothing and passes.</summary>
    <StaFact> <Trait("Kind", "UiLayout")>
    Public Sub Render()
        Dim req As CaptureRequest = CaptureRequest.Load()
        If req Is Nothing OrElse Not req.Shown Then Return

        Sta.Run(
            Sub()
                Dim program As String = Catalogs.ProgramOf(req.Window)
                Dim baseHost = Catalogs.Host(program)

                Dim initialCatalog As KitCatalog
                Using SceneLanguage.Apply("ru")
                    initialCatalog = Catalogs.Build(program, "default")
                End Using
                KitApp.EnsureForTest(baseHost, initialCatalog)

                Dim entries = ReviewCapture.ResolveEntries(initialCatalog, req)
                If entries.Count = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "not-applicable")
                    Return
                End If

                Dim sets = req.Sets
                If sets Is Nothing OrElse sets.Length = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "error", "-Set is required with -Shown")
                    Return
                End If

                Dim prof As KitProfile = If(String.Equals(req.Profile, "ordinary", StringComparison.OrdinalIgnoreCase),
                                            KitProfile.Ordinary, KitProfile.Compact)

                For Each entryPair In entries
                    Dim isDialog As Boolean = entryPair.Item1
                    Dim entryId As String = entryPair.Item2
                    For Each st As String In req.States
                        For Each setId As String In sets
                            For Each lang As String In req.Languages
                                For Each theme As String In req.Themes
                                    For Each sc As Integer In req.Scales
                                        Dim scene As New ProbeScene With {
                                            .Language = lang,
                                            .ScalePercent = sc,
                                            .InterfacePercent = req.[Interface],
                                            .TextPercent = req.Text,
                                            .Profile = prof,
                                            .Theme = theme,
                                            .SetId = setId,
                                            .Size = req.Size,
                                            .State = st
                                        }
                                        If String.Equals(setId, SceneSets.Live, StringComparison.OrdinalIgnoreCase) Then
                                            CaptureProduct(req, scene, entryId)
                                        Else
                                            CaptureTestHost(req, program, baseHost, scene, isDialog, entryId)
                                        End If
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next
            End Sub)
    End Sub

    Private Shared Sub CaptureTestHost(req As CaptureRequest, program As String, baseHost As IKitHost,
                                       scene As ProbeScene, isDialog As Boolean, entryId As String)
        Dim outPath As String = Path.Combine(req.OutDir, CaptureName.FileName(req.Window, entryId, scene))

        If Not Environment.UserInteractive Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", "session is not interactive")
            Return
        End If

        If String.Equals(scene.Theme, "contrast", StringComparison.OrdinalIgnoreCase) AndAlso Not SystemParameters.HighContrast Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "the desktop is not in high contrast")
            Return
        End If

        If isDialog Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable", "shown dialog capture not configured")
            Return
        End If

        Dim win As KitWindow = Nothing
        Dim prevMask As Boolean = Fms.UiKit.Dialogs.HandOverView.MaskSecrets
        Fms.UiKit.Dialogs.HandOverView.MaskSecrets = True
        Try
            Using SceneLanguage.Apply(scene.Language)
                Dim dataState As String = If(Catalogs.Produces(program, scene.State), scene.State, "default")
                Dim cat As KitCatalog = Catalogs.Build(program, dataState)
                Dim spec As WindowSpec = cat.Find(req.Window)
                If spec Is Nothing Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                    Return
                End If

                Dim sh As New SceneHost(baseHost, scene, SceneSets.Parts(scene.SetId)) With {.Headless = False}
                Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                If tree IsNot Nothing AndAlso Not ModelWalk.Entries(tree, sh.Parts).Any(Function(e) String.Equals(e.Id, entryId, StringComparison.Ordinal)) Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                    Return
                End If

                KitApp.EnsureForTest(sh, cat)
                KitApp.ApplyBaseDictionaries(Application.Current, sh)
                win = New KitWindow(spec, sh) With {
                    .WindowStartupLocation = WindowStartupLocation.Manual,
                    .Left = 40.0,
                    .Top = 40.0,
                    .ShowActivated = False
                }
                If win.HasShell Then
                    win.Navigate(entryId, Nothing)
                End If

                Dim rendered As Boolean = False
                AddHandler win.SourceInitialized,
                    Sub(s, e)
                        Dim src = TryCast(PresentationSource.FromVisual(win), HwndSource)
                        If src IsNot Nothing AndAlso src.CompositionTarget IsNot Nothing Then
                            src.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly
                        End If
                    End Sub
                AddHandler win.ContentRendered, Sub(s, e) rendered = True
                win.Show()

                Dim deadline As Long = Environment.TickCount64 + 5000L
                While Not rendered AndAlso Environment.TickCount64 < deadline
                    ProbeStage.DrainDispatcher(DispatcherPriority.Background)
                    Thread.Sleep(10)
                End While
                ProbeStage.DrainDispatcher(DispatcherPriority.ApplicationIdle)
                Thread.Sleep(200)
                ProbeStage.DrainDispatcher(DispatcherPriority.ApplicationIdle)

                Dim dpiScale = VisualTreeHelper.GetDpi(win)
                Dim actualScale As Integer = CInt(Math.Round(dpiScale.DpiScaleX * 100.0, MidpointRounding.AwayFromZero))
                If actualScale <> scene.ScalePercent Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error",
                        $"the display is at {actualScale} %, the capture asks for {scene.ScalePercent} %")
                    Return
                End If

                Dim hwnd As IntPtr = New WindowInteropHelper(win).Handle
                If hwnd = IntPtr.Zero Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", "window handle is zero")
                    Return
                End If

                Dim bmp As BitmapSource = Grab(hwnd)
                Dim refusal As String = RenderCheck.Refusal(bmp, 0, 0)
                If refusal IsNot Nothing Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", refusal)
                    Return
                End If

                PageRenderer.Save(bmp, outPath)
                WriteSidecar(outPath, "test-host", "test-host: no profile is read", req, scene, entryId, bmp.PixelWidth, bmp.PixelHeight)
                CaptureRequest.AppendResult(req.ResultFile, outPath, "ok")
            End Using
        Catch ex As Exception
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", ex.Message)
        Finally
            Fms.UiKit.Dialogs.HandOverView.MaskSecrets = prevMask
            If win IsNot Nothing Then
                Try
                    win.Close()
                Catch
                End Try
            End If
        End Try
    End Sub

    Private Shared Sub CaptureProduct(req As CaptureRequest, scene As ProbeScene, entryId As String)
        Dim outPath As String = Path.Combine(req.OutDir, CaptureName.FileName(req.Window, entryId, scene))

        If Not String.Equals(scene.State, "default", StringComparison.Ordinal) Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "product host accepts only state 'default'")
            Return
        End If

        If String.Equals(scene.Theme, "contrast", StringComparison.OrdinalIgnoreCase) AndAlso Not SystemParameters.HighContrast Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "the desktop is not in high contrast")
            Return
        End If

        Dim program As String = Catalogs.ProgramOf(req.Window)
        Dim procNames As String() = If(String.Equals(program, "manager", StringComparison.Ordinal),
                                       New String() {"FastMediaSorterCompanion"},
                                       New String() {"FastMediaSorter_LITE", "FastMediaSorter_x86"})
        For Each procName As String In procNames
            If Process.GetProcessesByName(procName).Length > 0 Then
                CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "the program is already running; close it first")
                Return
            End If
        Next

        ' Slices 30-A and 30-B will add CLI commands to open kit windows at a page.
        CaptureRequest.AppendResult(req.ResultFile, outPath, "error",
            $"no command opens {req.Window}/{entryId} in the built program")
    End Sub

    Friend Shared Function Grab(hwnd As IntPtr) As BitmapSource
        If hwnd = IntPtr.Zero Then Return Nothing
        Dim rect As NativeCapture.NativeRect
        Dim hr As Integer = NativeCapture.DwmGetWindowAttribute(hwnd, 9, rect, Marshal.SizeOf(Of NativeCapture.NativeRect)())
        If hr <> 0 OrElse rect.Right <= rect.Left OrElse rect.Bottom <= rect.Top Then
            If Not NativeCapture.GetWindowRect(hwnd, rect) Then Return Nothing
        End If
        Dim w As Integer = rect.Right - rect.Left
        Dim h As Integer = rect.Bottom - rect.Top
        If w <= 0 OrElse h <= 0 Then Return Nothing

        Using bmp As New System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
            Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(bmp)
                Dim hdc As IntPtr = g.GetHdc()
                Try
                    If Not NativeCapture.PrintWindow(hwnd, hdc, 2UI) Then
                        NativeCapture.PrintWindow(hwnd, hdc, 0UI)
                    End If
                Finally
                    g.ReleaseHdc(hdc)
                End Try
            End Using

            Dim hBitmap As IntPtr = bmp.GetHbitmap()
            Try
                Dim src As BitmapSource = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())
                src.Freeze()
                Return src
            Finally
                NativeCapture.DeleteObject(hBitmap)
            End Try
        End Using
    End Function

    Friend Shared Function TopWindowOf(processId As Integer, timeoutMs As Integer) As IntPtr
        Dim deadline As Long = Environment.TickCount64 + timeoutMs
        While Environment.TickCount64 < deadline
            Dim found As IntPtr = IntPtr.Zero
            NativeCapture.EnumWindows(
                Function(hwnd, lParam)
                    Dim pid As UInteger = 0UI
                    NativeCapture.GetWindowThreadProcessId(hwnd, pid)
                    If CInt(pid) = processId AndAlso NativeCapture.IsWindowVisible(hwnd) Then
                        found = hwnd
                        Return False
                    End If
                    Return True
                End Function, IntPtr.Zero)
            If found <> IntPtr.Zero Then Return found
            Thread.Sleep(50)
        End While
        Return IntPtr.Zero
    End Function

    Private Shared Sub WriteSidecar(pngPath As String, hostKind As String, isolatedProfile As String,
                                    req As CaptureRequest, scene As ProbeScene, entryId As String,
                                    pixelWidth As Integer, pixelHeight As Integer)
        Dim jsonPath As String = Path.ChangeExtension(pngPath, ".json")
        Dim payload As New Dictionary(Of String, Object) From {
            {"method", Method},
            {"host", hostKind},
            {"isolatedProfile", isolatedProfile},
            {"window", req.Window},
            {"entry", entryId},
            {"state", scene.State},
            {"set", scene.SetId},
            {"language", scene.Language},
            {"theme", scene.Theme},
            {"scale", scene.ScalePercent},
            {"profile", If(scene.Profile = KitProfile.Ordinary, "ordinary", "compact")},
            {"pixelWidth", pixelWidth},
            {"pixelHeight", pixelHeight},
            {"tree", If(req.TreeLabel, "")}
        }
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(payload), New UTF8Encoding(False))
    End Sub

End Class

Friend NotInheritable Class NativeCapture

    Friend Delegate Function EnumWindowsProc(hwnd As IntPtr, lParam As IntPtr) As Boolean

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function PrintWindow(hwnd As IntPtr, hdc As IntPtr, flags As UInteger) As Boolean
    End Function

    <DllImport("dwmapi.dll")>
    Friend Shared Function DwmGetWindowAttribute(hwnd As IntPtr, attribute As Integer, ByRef rect As NativeRect,
                                                 size As Integer) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function GetWindowRect(hwnd As IntPtr, ByRef rect As NativeRect) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function EnumWindows(callback As EnumWindowsProc, lParam As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetWindowThreadProcessId(hwnd As IntPtr, ByRef processId As UInteger) As UInteger
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function IsWindowVisible(hwnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Shared Function PostMessageW(hwnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr) As Boolean
    End Function

    <DllImport("gdi32.dll")>
    Friend Shared Function DeleteObject(hObject As IntPtr) As Boolean
    End Function

End Class
