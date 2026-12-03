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
Imports System.Windows.Automation
Imports System.Windows.Interop
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Windows.Threading
Imports Fms.UiKit.Dialogs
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
                Dim programs As String() = Catalogs.ProgramsOf(req.Window)

                Dim entries = ReviewCapture.ResolveEntries(programs, req)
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
                    ' KIT_API 7.2: a window id may belong to both programs ("ask"); each entry runs
                    ' against the catalog and host of the program that declares it.
                    Dim program As String = entryPair.Item3
                    Dim baseHost = Catalogs.Host(program)

                    Dim initialCatalog As KitCatalog
                    Using SceneLanguage.Apply("ru")
                        initialCatalog = Catalogs.Build(program, "default")
                    End Using
                    KitApp.EnsureForTest(baseHost, initialCatalog)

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
                                            CaptureProduct(req, scene, isDialog, entryId, program)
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

        Dim win As Window = Nothing
        Dim prevMask As Boolean = HandOverView.MaskSecrets
        HandOverView.MaskSecrets = True
        Try
            Using language = SceneLanguage.Apply(scene.Language), account = ManagerAccount.EnterStateScope(program, scene.State)
                Dim dataState As String = If(Catalogs.Produces(program, scene.State), scene.State, "default")
                Dim cat As KitCatalog = Catalogs.Build(program, dataState, scene.SetId)
                Dim sh As New SceneHost(baseHost, scene, SceneSets.Parts(scene.SetId)) With {.Headless = False}
                KitApp.EnsureForTest(sh, cat)
                KitApp.ApplyBaseDictionaries(Application.Current, sh)

                If isDialog Then
                    Dim dialogScene As DialogScene = ReviewCapture.FindDialog(cat, req.Window, entryId)
                    Dim dialogSpec As DialogSpec = dialogScene?.Build?.Invoke(scene.State)
                    If dialogSpec IsNot Nothing Then win = KitDialogs.Build(dialogSpec, sh)
                Else
                    Dim spec As WindowSpec = cat.Find(req.Window)
                    If spec IsNot Nothing Then
                        Dim tree As NavTree = spec.Tree?.Invoke()
                        If tree Is Nothing OrElse ModelWalk.Entries(tree, sh.Parts).Any(Function(e) String.Equals(e.Id, entryId, StringComparison.Ordinal)) Then
                            win = New KitWindow(spec, sh)
                            Dim kitWindow As KitWindow = DirectCast(win, KitWindow)
                            If kitWindow.HasShell Then
                                kitWindow.Navigate(entryId, Nothing)
                                ProbeStage.RequirePage(kitWindow, spec, entryId)
                            End If
                        End If
                    End If
                End If

                If win Is Nothing Then
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "not-applicable")
                    Return
                End If
                win.WindowStartupLocation = WindowStartupLocation.Manual
                win.Left = 40.0
                win.Top = 40.0
                win.ShowActivated = False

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
            If win IsNot Nothing Then
                Try
                    Dim dialog As KitDialog = TryCast(win, KitDialog)
                    If dialog Is Nothing Then
                        win.Close()
                    Else
                        dialog.CloseWithOutcome(New DialogOutcome("capture-complete", AnswerRole.Cancel, False, Nothing, Nothing))
                    End If
                Catch
                End Try
            End If
            HandOverView.MaskSecrets = prevMask
        End Try
    End Sub

    Private Shared Sub CaptureProduct(req As CaptureRequest, scene As ProbeScene, isDialog As Boolean, entryId As String, program As String)
        Dim outPath As String = Path.Combine(req.OutDir, CaptureName.FileName(req.Window, entryId, scene))

        If Not String.Equals(scene.State, "default", StringComparison.Ordinal) Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "product host accepts only state 'default'")
            Return
        End If

        If String.Equals(scene.Theme, "contrast", StringComparison.OrdinalIgnoreCase) AndAlso Not SystemParameters.HighContrast Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "the desktop is not in high contrast")
            Return
        End If

        Dim manager As Boolean = String.Equals(program, "manager", StringComparison.Ordinal)
        ' A dialog without a product command of its own is reached through a declared route (ProductRoutes.vb): the
        ' product landing, then the controls named by automation ID.
        Dim route As ProductRoute = If(isDialog, ProductRoute.Find(req.Window, entryId), Nothing)
        Dim arguments As String() = If(route IsNot Nothing, route.Arguments,
                                       ProductArguments(req.Window, entryId, manager, isDialog))
        If arguments Is Nothing Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"no capture route opens {req.Window}/{entryId} in the built program")
            Return
        End If

        ' A disposable capture profile (FMSWIN-0486): language and theme are written into that profile's own settings
        ' hive and read back before the program starts, so the sidecar can say they were verified. In any other
        ' profile nothing is written and both stay "unverified".
        ' The owner's own account is the second route (owner decision of 2026-12-02, after the Windows Sandbox route proved
        ' unusable on the capture machine): with FMS_UI_CAPTURE_OWN_PROFILE=1 the five scene values are saved, written,
        ' verified and put back after the program has exited (ConfigureOwnProfile / RestoreOwnProfile).
        Dim disposableProfile As String = DisposableProfileName()
        Dim ownProfile As Boolean = disposableProfile.Length = 0 AndAlso OwnProfileRequested()
        Dim profileLabel As String = If(ownProfile, "own:" & Environment.UserName, disposableProfile)
        If route IsNot Nothing AndAlso profileLabel.Length = 0 Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error",
                $"opening this dialog for capture requires a disposable capture profile or {OwnProfileVariable}=1")
            Return
        End If
        Dim verifiedLanguage As String = "unverified"
        Dim verifiedTheme As String = "unverified"

        Dim procNames As String() = If(manager,
                                       New String() {"FastMediaSorterCompanion"},
                                       New String() {"FastMediaSorter_LITE", "FastMediaSorter_x86"})
        Dim ownSession As Integer = Process.GetCurrentProcess().SessionId
        For Each procName As String In procNames
            Dim running As Process() = Process.GetProcessesByName(procName)
            Dim blocking As Boolean = False
            For Each instance As Process In running
                ' Another Windows session is another user's desktop; it is not the disposable profile's program.
                If disposableProfile.Length = 0 OrElse instance.SessionId = ownSession Then blocking = True
                instance.Dispose()
            Next
            If blocking Then
                CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "the program is already running; close it first")
                Return
            End If
        Next

        ' Both programs sit side by side in the product folder (build.ps1 Deploy-CompanionExe, the installer's {app});
        ' the companion\ subfolder holds only the share worker.
        Dim relativeExe As String = If(manager, "FastMediaSorterCompanion.exe", "FastMediaSorter_LITE.exe")
        ' FMS_UI_CAPTURE_PRODUCT_DIR names another folder that holds the built programs (a fresh publish in scratch), so
        ' bin\Release - the deploy folder of build.ps1 - is not overwritten just to capture.
        Dim productDir As String = Environment.GetEnvironmentVariable("FMS_UI_CAPTURE_PRODUCT_DIR")
        Dim exe As String = If(String.IsNullOrEmpty(productDir),
                               RepoRoot.Combine("bin", "Release", relativeExe),
                               Path.Combine(productDir, relativeExe))
        Dim start As New ProcessStartInfo(exe) With {.UseShellExecute = False, .WorkingDirectory = Path.GetDirectoryName(exe)}
        start.Environment("FMS_UI_KIT") = If(route IsNot Nothing, route.HostWindow, req.Window)
        For Each argument As String In arguments
            start.ArgumentList.Add(argument)
        Next

        ' Configured last, right before the program starts, so every earlier refusal leaves the hive untouched.
        Dim ownSnapshot As Dictionary(Of String, String) = Nothing
        If profileLabel.Length > 0 Then
            Dim profileRefusal As String = If(ownProfile,
                ConfigureOwnProfile(scene.Language, scene.Theme, ownSnapshot),
                ConfigureDisposableProfile(scene.Language, scene.Theme))
            If profileRefusal IsNot Nothing Then
                RestoreOwnProfile(ownSnapshot)
                CaptureRequest.AppendResult(req.ResultFile, outPath, "error", profileRefusal)
                Return
            End If
            verifiedLanguage = scene.Language
            verifiedTheme = scene.Theme
        End If

        Try
            Using startedProcess As Process = Process.Start(start)
                Dim hwnd As IntPtr = IntPtr.Zero
                Try
                    If route IsNot Nothing Then
                        hwnd = OpenRouteDialog(startedProcess.Id, route)
                    Else
                        hwnd = TopWindowOf(startedProcess.Id, 5000, Function(candidate) ShowsProductPage(candidate, req.Window, entryId))
                    End If
                    If hwnd = IntPtr.Zero Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                        Return
                    End If

                    ' The window follows the requested scale to a monitor that stands at it; the observed scale of the
                    ' window itself, not the request, is what the capture is attested at.
                    Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                    If scaleRefusal IsNot Nothing Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                        Return
                    End If

                    Dim bmp As BitmapSource = Grab(hwnd)
                    Dim refusal As String = RenderCheck.Refusal(bmp, 0, 0)
                    If refusal IsNot Nothing Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", refusal)
                        Return
                    End If

                    ' The registry value says what was asked; the picture says what the program drew. A dark window
                    ' that renders light (or the reverse) is not attested as the requested theme.
                    If profileLabel.Length > 0 Then
                        Dim themeRefusal As String = ThemeRenderRefusal(scene.Theme, MeanLuminance(bmp))
                        If themeRefusal IsNot Nothing Then
                            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", themeRefusal)
                            Return
                        End If
                    End If

                    PageRenderer.Save(bmp, outPath)
                    WriteSidecar(outPath, "product-exe", profileLabel, req, scene, entryId, bmp.PixelWidth, bmp.PixelHeight,
                                 language:=verifiedLanguage, theme:=verifiedTheme)
                    CaptureRequest.AppendResult(req.ResultFile, outPath, "ok")
                Finally
                    If Not startedProcess.HasExited Then
                        ' A routed dialog is closed through its own cancel path (WM_CLOSE) before the program is asked to exit.
                        If route IsNot Nothing AndAlso hwnd <> IntPtr.Zero Then NativeCapture.PostMessageW(hwnd, &H10UI, IntPtr.Zero, IntPtr.Zero)
                        startedProcess.CloseMainWindow()
                        If Not startedProcess.WaitForExit(10000) Then
                            startedProcess.Kill()
                            startedProcess.WaitForExit(2000)
                        End If
                    End If
                End Try
            End Using
        Catch ex As Exception
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", ex.Message)
        Finally
            ' After the program has exited (it may rewrite its settings while closing): the owner's values go back.
            RestoreOwnProfile(ownSnapshot)
        End Try
    End Sub

    ''' <summary>
    ''' Drives the started program along a declared route and returns the handle of the dialog it shows, or zero when
    ''' the host window, one of the controls or the dialog did not appear within 5 s each (nothing is then captured).
    ''' </summary>
    Private Shared Function OpenRouteDialog(processId As Integer, route As ProductRoute) As IntPtr
        Dim hostWindow As IntPtr = TopWindowOf(processId, 5000,
            Function(candidate) AutomationIdOf(candidate) = route.HostWindow AndAlso RouteControl(candidate, route.Steps(0)) IsNot Nothing)
        If hostWindow = IntPtr.Zero Then Return IntPtr.Zero

        For Each routeStep As ProductRoute.RouteStep In route.Steps
            Dim control As AutomationElement = Nothing
            Dim deadline As Long = Environment.TickCount64 + 5000
            While control Is Nothing AndAlso Environment.TickCount64 < deadline
                control = If(routeStep.Kind = ProductRoute.StepKind.InvokeMenu,
                             RouteMenuControl(processId, hostWindow, routeStep.AutomationId),
                             RouteControl(hostWindow, routeStep))
                If control Is Nothing Then Thread.Sleep(100)
            End While
            If control Is Nothing Then Return IntPtr.Zero
            If Not PressRouteControl(control, routeStep.Kind) Then Return IntPtr.Zero
        Next

        Return TopWindowOf(processId, 5000, Function(candidate) AutomationIdOf(candidate) = route.DialogId)
    End Function

    Private Shared Function AutomationIdOf(hwnd As IntPtr) As String
        Try
            Return AutomationElement.FromHandle(hwnd).Current.AutomationId
        Catch ex As ElementNotAvailableException
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' The one enabled, on-screen control of the right type that carries the step's automation ID inside the window,
    ''' else Nothing (several matches are as unusable as none: the capture would press the wrong one).
    ''' </summary>
    Friend Shared Function RouteControl(window As IntPtr, routeStep As ProductRoute.RouteStep) As AutomationElement
        Try
            Dim controlType As ControlType = If(routeStep.Kind = ProductRoute.StepKind.Invoke, ControlType.Button,
                                                If(routeStep.Kind = ProductRoute.StepKind.InvokeMenu, ControlType.MenuItem, ControlType.CheckBox))
            Dim conditions As New AndCondition(
                New PropertyCondition(AutomationElement.AutomationIdProperty, routeStep.AutomationId),
                New PropertyCondition(AutomationElement.ControlTypeProperty, controlType),
                New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                New PropertyCondition(AutomationElement.IsEnabledProperty, True))
            Dim found As AutomationElementCollection = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, conditions)
            Return If(found.Count = 1, found(0), Nothing)
        Catch ex As ElementNotAvailableException
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' The one enabled, on-screen menu item opened from an overflow menu: checked under the host window first and then
    ''' across top-level popups owned by the process, because WPF ContextMenu popups sit in their own HWND.
    ''' </summary>
    Friend Shared Function RouteMenuControl(processId As Integer, window As IntPtr, automationId As String) As AutomationElement
        Try
            Dim conditions As New AndCondition(
                New PropertyCondition(AutomationElement.AutomationIdProperty, automationId),
                New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                New PropertyCondition(AutomationElement.IsEnabledProperty, True))
            Dim inside As AutomationElementCollection = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, conditions)
            If inside.Count = 1 Then Return inside(0)
            If inside.Count > 1 Then Return Nothing

            Dim matches As New List(Of AutomationElement)()
            Dim topWindows As AutomationElementCollection = AutomationElement.RootElement.FindAll(
                TreeScope.Children, New PropertyCondition(AutomationElement.ProcessIdProperty, processId))
            For Each topWindow As AutomationElement In topWindows
                Try
                    If New IntPtr(topWindow.Current.NativeWindowHandle) = window Then Continue For
                    Dim found As AutomationElementCollection = topWindow.FindAll(TreeScope.Descendants, conditions)
                    For Each item As AutomationElement In found
                        matches.Add(item)
                    Next
                Catch ex As ElementNotAvailableException
                End Try
            Next
            Return If(matches.Count = 1, matches(0), Nothing)
        Catch ex As ElementNotAvailableException
            Return Nothing
        End Try
    End Function

    Private Shared Function PressRouteControl(control As AutomationElement, kind As ProductRoute.StepKind) As Boolean
        Try
            Dim pattern As Object = Nothing
            If kind = ProductRoute.StepKind.Invoke OrElse kind = ProductRoute.StepKind.InvokeMenu Then
                If Not control.TryGetCurrentPattern(InvokePattern.Pattern, pattern) Then Return False
                DirectCast(pattern, InvokePattern).Invoke()
                Return True
            End If
            If Not control.TryGetCurrentPattern(TogglePattern.Pattern, pattern) Then Return False
            Dim toggle As TogglePattern = DirectCast(pattern, TogglePattern)
            If toggle.Current.ToggleState <> ToggleState.On Then toggle.Toggle()
            Return toggle.Current.ToggleState = ToggleState.On
        Catch ex As ElementNotAvailableException
            Return False
        End Try
    End Function

    Private Shared Function ProductArguments(windowId As String, pageId As String, manager As Boolean, isDialog As Boolean) As String()
        If isDialog Then Return Nothing
        If Not manager Then
            Return If(windowId = "settings", New String() {"settings", "open", pageId}, Nothing)
        End If
        Select Case windowId
            Case "share-main", "scheduled-manager", "scheduled-history", "exchange-server"
                Return {"show", "--page", pageId}
        End Select
        Return Nothing
    End Function

    Private Shared Function ShowsProductPage(hwnd As IntPtr, windowId As String, pageId As String) As Boolean
        Try
            Dim window As AutomationElement = AutomationElement.FromHandle(hwnd)
            If window Is Nothing OrElse window.Current.AutomationId <> windowId Then Return False
            Dim page As New PropertyCondition(AutomationElement.AutomationIdProperty, pageId)
            Dim visible As New PropertyCondition(AutomationElement.IsOffscreenProperty, False)
            For Each element As AutomationElement In window.FindAll(TreeScope.Descendants, New AndCondition(page, visible))
                Dim selection As Object = Nothing
                If Not element.TryGetCurrentPattern(SelectionItemPattern.Pattern, selection) OrElse
                    DirectCast(selection, SelectionItemPattern).Current.IsSelected Then Return True
            Next
            Return False
        Catch ex As ElementNotAvailableException
            Return False
        End Try
    End Function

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

    ''' <summary>The display scale in percent for a DPI value (96 is 100, 168 is 175, 216 is 225).</summary>
    Friend Shared Function ScaleOfDpi(dpi As UInteger) As Integer
        Return CInt(Math.Round(dpi * 100.0 / 96.0, MidpointRounding.AwayFromZero))
    End Function

    ''' <summary>
    ''' Brings a shown window to the requested display scale by moving it to a monitor that stands at that scale (the
    ''' program re-lays itself out on the DPI change), then waits until the window reports that scale and stops
    ''' moving. Nothing when it stands at the scale, else the sentence that refuses the capture. The scale is the
    ''' monitor's, never a switch in the program: the program under capture is not touched.
    ''' </summary>
    Friend Shared Function MoveToScale(hwnd As IntPtr, scalePercent As Integer) As String
        If ScaleOfDpi(NativeCapture.GetDpiForWindow(hwnd)) = scalePercent Then Return Nothing

        Dim previous As IntPtr = NativeCapture.SetThreadDpiAwarenessContext(New IntPtr(-4))
        Try
            Dim monitors As List(Of NativeCapture.MonitorRow) = NativeCapture.Monitors()
            Dim target As NativeCapture.MonitorRow = monitors.FirstOrDefault(Function(m) m.ScalePercent = scalePercent)
            If target Is Nothing Then
                Dim have As String = String.Join(", ", monitors.Select(Function(m) m.ScalePercent).Distinct().OrderBy(Function(s) s))
                Return $"no monitor stands at {scalePercent} %; the monitors are at {have} %"
            End If

            ' SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
            If Not NativeCapture.SetWindowPos(hwnd, IntPtr.Zero, target.WorkLeft + 80, target.WorkTop + 80, 0, 0, &H1UI Or &H4UI Or &H10UI) Then
                Return $"the window could not be moved to the monitor at {scalePercent} %"
            End If

            Dim deadline As Long = Environment.TickCount64 + 5000
            While ScaleOfDpi(NativeCapture.GetDpiForWindow(hwnd)) <> scalePercent
                If Environment.TickCount64 >= deadline Then
                    Return $"the window did not take the {scalePercent} % scale after the move"
                End If
                Thread.Sleep(50)
            End While

            ' The layout settles after the DPI change: wait for two equal rectangles 200 ms apart (at most 4 s).
            Dim settle As Long = Environment.TickCount64 + 4000
            Dim last As NativeCapture.NativeRect
            NativeCapture.GetWindowRect(hwnd, last)
            While Environment.TickCount64 < settle
                Thread.Sleep(200)
                Dim now As NativeCapture.NativeRect
                NativeCapture.GetWindowRect(hwnd, now)
                If now.Left = last.Left AndAlso now.Top = last.Top AndAlso now.Right = last.Right AndAlso now.Bottom = last.Bottom Then Exit While
                last = now
            End While
            Return Nothing
        Finally
            If previous <> IntPtr.Zero Then NativeCapture.SetThreadDpiAwarenessContext(previous)
        End Try
    End Function

    Friend Shared Function TopWindowOf(processId As Integer, timeoutMs As Integer, matches As Func(Of IntPtr, Boolean)) As IntPtr
        Dim deadline As Long = Environment.TickCount64 + timeoutMs
        While Environment.TickCount64 < deadline
            Dim found As IntPtr = IntPtr.Zero
            NativeCapture.EnumWindows(
                Function(hwnd, lParam)
                    Dim pid As UInteger = 0UI
                    NativeCapture.GetWindowThreadProcessId(hwnd, pid)
                    If CInt(pid) = processId AndAlso NativeCapture.IsWindowVisible(hwnd) AndAlso matches(hwnd) Then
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

    Private Const SettingsApp As String = "SZA"
    Private Const SettingsSection As String = "FastMediaSorter"

    ''' <summary>The 13 UI languages of the mainline programs (<c>Localization.Codes</c>).</summary>
    Private Shared ReadOnly ShippedLanguages As String() =
        {"en", "ru", "uk", "de", "it", "es", "fr", "pt", "ar", "hi", "bn", "ur", "zh"}

    ''' <summary>
    ''' The Windows account this process runs in when it is a disposable capture profile - an account named
    ''' <c>fmscap*</c> or the Windows Sandbox user - else "". Only there may a capture write the programs' settings
    ''' hive (FMSWIN-0486, decision of 2026-12-01); the machine's own profile is never written.
    ''' </summary>
    Friend Shared Function DisposableProfileName() As String
        Return DisposableAccountName(Environment.UserName)
    End Function

    ''' <summary>The account name itself when it is a disposable capture account, else "" (the pure half of the decision).</summary>
    Friend Shared Function DisposableAccountName(user As String) As String
        If String.IsNullOrEmpty(user) Then Return ""
        If user.StartsWith("fmscap", StringComparison.OrdinalIgnoreCase) OrElse
           String.Equals(user, "WDAGUtilityAccount", StringComparison.OrdinalIgnoreCase) Then Return user
        Return ""
    End Function

    ''' <summary>
    ''' Writes the language and the theme of a scene into the settings hive of the current (disposable) profile with the
    ''' API the programs read it with, marks both first-run wizards done so the requested window is the one that opens,
    ''' and reads the language and the theme back. Nothing when they agree, else the sentence that refuses the capture.
    ''' </summary>
    Friend Shared Function ConfigureDisposableProfile(language As String, theme As String) As String
        Dim storedTheme As String = Nothing
        Dim invalid As String = ValidateScene(language, theme, storedTheme)
        If invalid IsNot Nothing Then Return invalid
        ' Defence in depth: whatever the caller checked, this function never writes outside a disposable account.
        If DisposableProfileName().Length = 0 Then Return "the settings hive is written only in a disposable capture profile"
        Return WriteSceneValues(SettingsApp, SettingsSection, language, storedTheme)
    End Function

    ' ---- The owner's own account (owner decision of 2026-12-02) ----------------------------------------------------------
    ' The programs read language, theme and the two first-run flags from one settings hive. In the owner's own account
    ' a capture run saves exactly those five values first, writes the scene's, and puts the saved ones back when the
    ' program has exited. A copy of the saved values sits in OwnProfileBackupPath for the whole run, so a run that dies
    ' is repaired by the next one (or by hand from that file). Nothing else of the hive is read or written by the host.

    Friend Const OwnProfileVariable As String = "FMS_UI_CAPTURE_OWN_PROFILE"
    Private Const AbsentValue As String = "<absent>"
    Private Shared ReadOnly ProfileValueNames As String() =
        {"UiLanguage", "Is_Russian_Language", "UiTheme", "WelcomeDone", "Welcome_ManagerDone"}

    ''' <summary>True when this run was started with <c>FMS_UI_CAPTURE_OWN_PROFILE=1</c> - the explicit opt-in.</summary>
    Friend Shared Function OwnProfileRequested() As Boolean
        Return String.Equals(Environment.GetEnvironmentVariable(OwnProfileVariable), "1", StringComparison.Ordinal)
    End Function

    Friend Shared Function OwnProfileBackupPath() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "FastMediaSorterCaptureBackup", "own-profile-backup.json")
    End Function

    ''' <summary>The language and the theme must be ones the product ships; <paramref name="storedTheme"/> is the value the hive keeps.</summary>
    Friend Shared Function ValidateScene(language As String, theme As String, ByRef storedTheme As String) As String
        storedTheme = Nothing
        If Array.IndexOf(ShippedLanguages, language) < 0 Then Return $"'{language}' is not a UI language of the product"
        Select Case theme
            Case "light", "dark" : storedTheme = theme
            Case "contrast" : storedTheme = "system"   ' high contrast resolves to the light palette on its own
            Case Else : Return $"'{theme}' is not a theme of the product"
        End Select
        Return Nothing
    End Function

    ''' <summary>Writes the five scene values into <paramref name="app"/>/<paramref name="section"/> and reads language and theme back.</summary>
    Friend Shared Function WriteSceneValues(app As String, section As String, language As String, storedTheme As String) As String
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiLanguage", language)
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Is_Russian_Language", If(language = "ru", "1", "0"))
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiTheme", storedTheme)
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "WelcomeDone", "1")
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Welcome_ManagerDone", "1")
        Dim readLanguage As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "")
        Dim readTheme As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "")
        If Not String.Equals(readLanguage, language, StringComparison.Ordinal) OrElse
           Not String.Equals(readTheme, storedTheme, StringComparison.Ordinal) Then
            Return "the capture profile did not keep the configured language and theme"
        End If
        Return Nothing
    End Function

    ''' <summary>The five values as they are now; a value that is not there is <c>&lt;absent&gt;</c>.</summary>
    Friend Shared Function SnapshotValues(app As String, section As String) As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each name As String In ProfileValueNames
            values(name) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, name, AbsentValue)
        Next
        Return values
    End Function

    ''' <summary>Puts a snapshot back: a saved value is written, an <c>&lt;absent&gt;</c> one is deleted again.</summary>
    Friend Shared Sub RestoreValues(app As String, section As String, values As Dictionary(Of String, String))
        If values Is Nothing Then Return
        For Each pair As KeyValuePair(Of String, String) In values
            If String.Equals(pair.Value, AbsentValue, StringComparison.Ordinal) Then
                Try
                    Microsoft.VisualBasic.Interaction.DeleteSetting(app, section, pair.Key)
                Catch ex As ArgumentException
                    ' Already gone: the value is absent, which is what the snapshot says.
                End Try
            Else
                Microsoft.VisualBasic.Interaction.SaveSetting(app, section, pair.Key, pair.Value)
            End If
        Next
    End Sub

    Friend Shared Sub SaveSnapshot(path As String, values As Dictionary(Of String, String))
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path))
        File.WriteAllText(path, JsonSerializer.Serialize(values), New UTF8Encoding(False))
    End Sub

    Friend Shared Function LoadSnapshot(path As String) As Dictionary(Of String, String)
        If Not File.Exists(path) Then Return Nothing
        Return JsonSerializer.Deserialize(Of Dictionary(Of String, String))(File.ReadAllText(path))
    End Function

    ''' <summary>
    ''' Own-account configuration: repairs a backup an earlier run left behind, saves the five values (in memory and in
    ''' <see cref="OwnProfileBackupPath"/>), writes the scene's and reads language and theme back. Nothing is written
    ''' without <c>FMS_UI_CAPTURE_OWN_PROFILE=1</c>. <paramref name="snapshot"/> is what <see cref="RestoreOwnProfile"/> puts back.
    ''' </summary>
    Friend Shared Function ConfigureOwnProfile(language As String, theme As String, ByRef snapshot As Dictionary(Of String, String)) As String
        snapshot = Nothing
        Dim storedTheme As String = Nothing
        Dim invalid As String = ValidateScene(language, theme, storedTheme)
        If invalid IsNot Nothing Then Return invalid
        If Not OwnProfileRequested() Then Return $"the machine's own settings hive is written only when {OwnProfileVariable}=1 is set for the run"

        Dim leftover As Dictionary(Of String, String) = LoadSnapshot(OwnProfileBackupPath())
        If leftover IsNot Nothing Then
            RestoreValues(SettingsApp, SettingsSection, leftover)
            File.Delete(OwnProfileBackupPath())
        End If
        snapshot = SnapshotValues(SettingsApp, SettingsSection)
        SaveSnapshot(OwnProfileBackupPath(), snapshot)
        Return WriteSceneValues(SettingsApp, SettingsSection, language, storedTheme)
    End Function

    ''' <summary>Puts the saved values back and removes the backup file. Nothing when no snapshot was taken.</summary>
    Friend Shared Sub RestoreOwnProfile(snapshot As Dictionary(Of String, String))
        If snapshot Is Nothing Then Return
        RestoreValues(SettingsApp, SettingsSection, snapshot)
        Try
            File.Delete(OwnProfileBackupPath())
        Catch ex As IOException
            ' The values are back; a stale copy is repaired (idempotently) by the next run.
        End Try
    End Sub

    ''' <summary>Mean luminance, 0 to 1, of a window picture (every fourth pixel).</summary>
    Friend Shared Function MeanLuminance(source As BitmapSource) As Double
        Dim converted As New FormatConvertedBitmap(source, PixelFormats.Bgra32, Nothing, 0)
        Dim stride As Integer = converted.PixelWidth * 4
        Dim pixels(stride * converted.PixelHeight - 1) As Byte
        converted.CopyPixels(pixels, stride, 0)
        Dim sum As Double = 0
        Dim count As Integer = 0
        For i As Integer = 0 To pixels.Length - 4 Step 16
            sum += 0.2126 * pixels(i + 2) + 0.7152 * pixels(i + 1) + 0.0722 * pixels(i)
            count += 1
        Next
        Return If(count = 0, 0.0, sum / count / 255.0)
    End Function

    ''' <summary>
    ''' Nothing when the luminance fits the theme the capture claims (light above 0.5, dark below 0.4; high contrast is
    ''' not judged), else the sentence that refuses the capture.
    ''' </summary>
    Friend Shared Function ThemeRenderRefusal(theme As String, luminance As Double) As String
        If String.Equals(theme, "light", StringComparison.Ordinal) AndAlso luminance < 0.5 Then
            Return $"the window drew dark (mean luminance {luminance:0.00}) but the capture asks for light"
        End If
        If String.Equals(theme, "dark", StringComparison.Ordinal) AndAlso luminance > 0.4 Then
            Return $"the window drew light (mean luminance {luminance:0.00}) but the capture asks for dark"
        End If
        Return Nothing
    End Function

    Private Shared Sub WriteSidecar(pngPath As String, hostKind As String, isolatedProfile As String,
                                    req As CaptureRequest, scene As ProbeScene, entryId As String,
                                    pixelWidth As Integer, pixelHeight As Integer,
                                    Optional language As String = Nothing, Optional theme As String = Nothing)
        Dim jsonPath As String = Path.ChangeExtension(pngPath, ".json")
        Dim payload As New Dictionary(Of String, Object) From {
            {"method", Method},
            {"host", hostKind},
            {"isolatedProfile", isolatedProfile},
            {"window", req.Window},
            {"entry", entryId},
            {"state", scene.State},
            {"set", scene.SetId},
            {"language", If(language, scene.Language)},
            {"theme", If(theme, scene.Theme)},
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
    Friend Shared Function GetDpiForWindow(hwnd As IntPtr) As UInteger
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

    Friend Delegate Function MonitorEnumProc(hMonitor As IntPtr, hdc As IntPtr, ByRef rect As NativeRect, data As IntPtr) As Boolean

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure NativeMonitorInfo
        Public Size As Integer
        Public Monitor As NativeRect
        Public Work As NativeRect
        Public Flags As UInteger
    End Structure

    <DllImport("user32.dll")>
    Friend Shared Function EnumDisplayMonitors(hdc As IntPtr, clip As IntPtr, callback As MonitorEnumProc, data As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Shared Function GetMonitorInfoW(hMonitor As IntPtr, ByRef info As NativeMonitorInfo) As Boolean
    End Function

    <DllImport("shcore.dll")>
    Friend Shared Function GetDpiForMonitor(hMonitor As IntPtr, dpiType As Integer, ByRef dpiX As UInteger, ByRef dpiY As UInteger) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function SetWindowPos(hwnd As IntPtr, insertAfter As IntPtr, x As Integer, y As Integer,
                                        width As Integer, height As Integer, flags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function SetThreadDpiAwarenessContext(context As IntPtr) As IntPtr
    End Function

    ''' <summary>One monitor of the desktop: where its work area starts (physical pixels) and its display scale.</summary>
    Friend NotInheritable Class MonitorRow
        Friend ReadOnly WorkLeft As Integer
        Friend ReadOnly WorkTop As Integer
        Friend ReadOnly ScalePercent As Integer

        Friend Sub New(workLeft As Integer, workTop As Integer, scalePercent As Integer)
            Me.WorkLeft = workLeft
            Me.WorkTop = workTop
            Me.ScalePercent = scalePercent
        End Sub
    End Class

    ''' <summary>The monitors of the desktop with their scales. The caller's thread must be per-monitor aware (v2) so the
    ''' coordinates are physical pixels.</summary>
    Friend Shared Function Monitors() As List(Of MonitorRow)
        Dim rows As New List(Of MonitorRow)()
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            Function(hMonitor As IntPtr, hdc As IntPtr, ByRef rect As NativeRect, data As IntPtr) As Boolean
                Dim info As New NativeMonitorInfo With {.Size = Marshal.SizeOf(Of NativeMonitorInfo)()}
                Dim dpiX As UInteger = 0UI
                Dim dpiY As UInteger = 0UI
                If GetMonitorInfoW(hMonitor, info) AndAlso GetDpiForMonitor(hMonitor, 0, dpiX, dpiY) = 0 Then
                    rows.Add(New MonitorRow(info.Work.Left, info.Work.Top, ShownCapture.ScaleOfDpi(dpiX)))
                End If
                Return True
            End Function, IntPtr.Zero)
        Return rows
    End Function

End Class
