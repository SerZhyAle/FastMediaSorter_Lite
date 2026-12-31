Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.Globalization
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
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell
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
                If req.Batch.Length = 0 Then
                    RenderRequest(req)
                    Return
                End If
                For Each part As CaptureRequest In req.Batch
                    Try
                        RenderRequest(part)
                    Catch ex As Exception
                        ' One group's failure is its own verdict; the other groups still run.
                        CaptureRequest.AppendResult(part.ResultFile, "", "error", ex.Message)
                    End Try
                Next
            End Sub)
    End Sub

    Private Shared Sub RenderRequest(req As CaptureRequest)
                Dim sets = req.Sets

                Dim surfaceRoutes As IReadOnlyList(Of ProductRoute) = ProductRoute.SurfaceEntries(req.Window)
                If surfaceRoutes.Count > 0 Then
                    If sets Is Nothing OrElse sets.Length = 0 Then
                        CaptureRequest.AppendResult(req.ResultFile, "", "error", "-Set is required with -Shown")
                        Return
                    End If
                    Dim surfProf As KitProfile = If(String.Equals(req.Profile, "touch", StringComparison.OrdinalIgnoreCase), KitProfile.Touch,
                                                    If(String.Equals(req.Profile, "ordinary", StringComparison.OrdinalIgnoreCase), KitProfile.Ordinary, KitProfile.Compact))
                    Dim requestedPages = If(req.Pages, Array.Empty(Of String)())
                    Dim chosenSurfaces As List(Of ProductRoute)
                    If requestedPages.Length = 0 OrElse requestedPages.Any(Function(p) String.Equals(p, "all", StringComparison.OrdinalIgnoreCase)) Then
                        chosenSurfaces = surfaceRoutes.ToList()
                    Else
                        chosenSurfaces = surfaceRoutes.Where(Function(r) requestedPages.Contains(r.DialogId, StringComparer.Ordinal)).ToList()
                    End If
                    Dim unknownSurfaces As New List(Of String)()
                    For Each reqId As String In requestedPages
                        If String.IsNullOrEmpty(reqId) OrElse String.Equals(reqId, "all", StringComparison.OrdinalIgnoreCase) Then Continue For
                        If Not surfaceRoutes.Any(Function(r) String.Equals(r.DialogId, reqId, StringComparison.Ordinal)) Then
                            Dim label As String = $"page '{reqId}'"
                            If Not unknownSurfaces.Contains(label) Then unknownSurfaces.Add(label)
                        End If
                    Next
                    If unknownSurfaces.Count > 0 Then
                        CaptureRequest.AppendResult(req.ResultFile, "", "error",
                            $"unknown capture target(s) for {req.Window}: {String.Join(", ", unknownSurfaces)}")
                        Return
                    End If
                    If chosenSurfaces.Count = 0 Then
                        CaptureRequest.AppendResult(req.ResultFile, "", "not-applicable")
                        Return
                    End If
                    For Each surfaceRoute In chosenSurfaces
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
                                                .Profile = surfProf,
                                                .Theme = theme,
                                                .SetId = setId,
                                                .Size = req.Size,
                                                .State = st
                                            }
                                            If String.Equals(setId, SceneSets.Live, StringComparison.OrdinalIgnoreCase) Then
                                                CaptureProduct(req, scene, False, surfaceRoute.DialogId, Catalogs.Viewer, True)
                                            Else
                                                CaptureRequest.AppendResult(req.ResultFile,
                                                    Path.Combine(req.OutDir, CaptureName.FileName(req.Window, surfaceRoute.DialogId, scene)),
                                                    "not-applicable")
                                            End If
                                        Next
                                    Next
                                Next
                            Next
                        Next
                    Next
                    Return
                End If

                Dim programs As String() = Catalogs.ProgramsOf(req.Window)

                Dim entries = ReviewCapture.ResolveEntries(programs, req)
                Dim unknown As List(Of String) = ReviewCapture.FindUnknownEntries(req, entries)
                If unknown.Count > 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "error",
                        $"unknown capture target(s) for {req.Window}: {String.Join(", ", unknown)}")
                    Return
                End If
                If entries.Count = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "not-applicable")
                    Return
                End If

                If sets Is Nothing OrElse sets.Length = 0 Then
                    CaptureRequest.AppendResult(req.ResultFile, "", "error", "-Set is required with -Shown")
                    Return
                End If

                Dim prof As KitProfile = If(String.Equals(req.Profile, "touch", StringComparison.OrdinalIgnoreCase), KitProfile.Touch,
                                            If(String.Equals(req.Profile, "ordinary", StringComparison.OrdinalIgnoreCase), KitProfile.Ordinary, KitProfile.Compact))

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
                    ' A single-page or canvas window draws no navigation, so no element carries its page id (FMSWIN-0572 / FMSWIN-0597).
                    Dim windowSpec As WindowSpec = initialCatalog.Find(req.Window)
                    Dim singlePage As Boolean = windowSpec IsNot Nothing AndAlso
                        (windowSpec.Kind = WindowKind.SinglePage OrElse windowSpec.Kind = WindowKind.Canvas)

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
                                            CaptureProduct(req, scene, isDialog, entryId, program, singlePage)
                                        Else
                                            CaptureTestHost(req, program, baseHost, scene, isDialog, entryId)
                                        End If
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next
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

                Dim bmp As BitmapSource = Grab(hwnd, CultureInfo.GetCultureInfo(scene.Language).TextInfo.IsRightToLeft)
                Dim refusal As String = ProductRenderRefusal(bmp, If(isDialog, "", req.Window))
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

    ''' <summary>How long a started program has to show its landing window (or the host window of a route): a cold start
    ''' of a heavy settings page took longer than 5 s in 3 of 8 scenes of the FMSWIN-0572 run.</summary>
    Friend Const LandingTimeoutMs As Integer = 15000

    ''' <summary>How long one route control has to appear after the previous step; a page that is drawn only after the
    ''' account connects (external-control) appears a few seconds after the landing.</summary>
    Friend Const StepTimeoutMs As Integer = 10000

    ''' <summary>How long a step the product may not offer (<see cref="ProductRoute.RouteStep.IfShown"/>) is waited
    ''' for before the route goes on without it.</summary>
    Friend Const OptionalStepTimeoutMs As Integer = 3000

    ''' <summary>How long the last press of a route has to show its dialog: the send-logs dialog collects its report
    ''' before it appears and took 6 to 12 s on the capture machine (FMSWIN-0597).</summary>
    Friend Const DialogTimeoutMs As Integer = 30000

    ''' <summary>How long the command that starts the program has to return: its own bound for a cold start is 30 s.</summary>
    Friend Const CommandReturnTimeoutMs As Integer = 45000

    ''' <summary>
    ''' Starts the program for a capture and returns the process that IS the program. Every route is a command whose cold
    ''' start is "start" (APP-COMMANDS 0.4 item AC): the process launched here starts the program as a process of its own,
    ''' hands it the command, prints the answer and exits, so the windows to look at belong to the instance it left.
    ''' The caller has checked that no instance ran before, so a process of that name in this session is the one.
    ''' </summary>
    Private Shared Function StartProgram(start As ProcessStartInfo, procNames As String(), ownSession As Integer) As Process
        Using launcher As Process = Process.Start(start)
            Dim returned As Boolean = launcher.WaitForExit(CommandReturnTimeoutMs)
            If Not returned Then
                launcher.Kill()
                launcher.WaitForExit(2000)
            End If
            Dim resident As Process = Nothing
            For Each procName As String In procNames
                For Each instance As Process In Process.GetProcessesByName(procName)
                    If resident Is Nothing AndAlso instance.SessionId = ownSession AndAlso instance.Id <> launcher.Id Then
                        resident = instance
                    Else
                        instance.Dispose()
                    End If
                Next
            Next
            If returned AndAlso resident IsNot Nothing Then Return resident
            ' A program this capture started must not live on into the next route's single instance.
            If resident IsNot Nothing Then
                resident.Kill()
                resident.WaitForExit(2000)
                resident.Dispose()
            End If
            Throw New InvalidOperationException(If(returned,
                $"the command exited {launcher.ExitCode} and left no program running",
                $"the command that starts the program did not return within {CommandReturnTimeoutMs} ms"))
        End Using
    End Function

    ''' <summary>The share workers of this session before a Share Manager capture starts, by process id and start time.
    ''' A worker is started by the Companion and outlives it (it owns its pipe), so the capture stops only the workers
    ''' that appear after this snapshot (FMSWIN-1127).</summary>
    Private Shared Function ShareWorkerSnapshot(ownSession As Integer) As Dictionary(Of Integer, DateTime)
        Dim snapshot As New Dictionary(Of Integer, DateTime)()
        For Each worker As Process In Process.GetProcessesByName("fms-share-worker")
            Try
                If worker.SessionId = ownSession Then snapshot(worker.Id) = worker.StartTime
            Catch
                ' The worker exited while it was listed: it is not a candidate for the capture to stop.
            Finally
                worker.Dispose()
            End Try
        Next
        Return snapshot
    End Function

    ''' <summary>Stops the share workers this capture started: a worker of this session that is not in the snapshot and
    ''' runs from the companion folder of the product this capture launched. Other workers are not touched (FMSWIN-1127).</summary>
    Private Shared Sub StopShareWorkersStartedSince(before As Dictionary(Of Integer, DateTime), companionDir As String, ownSession As Integer)
        Dim folder As String = companionDir.TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        For Each worker As Process In Process.GetProcessesByName("fms-share-worker")
            Try
                If worker.SessionId <> ownSession Then Continue For
                If before.ContainsKey(worker.Id) AndAlso before(worker.Id) = worker.StartTime Then Continue For
                Dim path As String = worker.MainModule.FileName
                If path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) Then
                    worker.Kill()
                    worker.WaitForExit(2000)
                End If
            Catch
                ' Exited already, or its path is not readable from this session: it is left alone.
            Finally
                worker.Dispose()
            End Try
        Next
    End Sub

    Private Shared Sub CaptureProduct(req As CaptureRequest, scene As ProbeScene, isDialog As Boolean, entryId As String, program As String,
                                      singlePage As Boolean)
        Dim outPath As String = Path.Combine(req.OutDir, CaptureName.FileName(req.Window, entryId, scene))

        Dim manager As Boolean = String.Equals(program, "manager", StringComparison.Ordinal)
        ' A target without a CLI command of its own (or requiring post-steps / compositing) is driven along a declared
        ' route (ProductRoutes.vb): the product landing, then automation IDs.
        Dim route As ProductRoute = ProductRoute.Find(req.Window, entryId, scene.State, isDialog)
        If Not String.Equals(scene.State, "default", StringComparison.Ordinal) AndAlso route Is Nothing Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", "product host accepts only state 'default' or a declared route state")
            Return
        End If
        Dim rawArguments As String() = If(route IsNot Nothing, route.Arguments,
                                          ProductArguments(req.Window, entryId, manager, isDialog))
        If rawArguments Is Nothing Then
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"no capture route opens {req.Window}/{entryId} in the built program")
            Return
        End If
        Dim arguments As String() = ExpandRouteArguments(rawArguments)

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
                $"opening this route for capture requires a disposable capture profile or {OwnProfileVariable}=1")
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
        start.Environment("FMS_UI_KIT") = If(route IsNot Nothing AndAlso Not route.NeedsViewerChrome, route.HostWindow, req.Window)
        For Each argument As String In arguments
            start.ArgumentList.Add(argument)
        Next

        ' Configured last, right before the program starts, so every earlier refusal leaves the hive untouched.
        Dim chrome As ViewerChromeMode = ViewerChromeMode.Unchanged
        If route IsNot Nothing AndAlso route.NeedsViewerChrome Then
            chrome = If(route.TargetKind = ProductRoute.RouteTargetKind.ViewerSurface, ViewerChromeMode.Pinned, ViewerChromeMode.Compact)
        End If
        Dim ownSnapshot As Dictionary(Of String, String) = Nothing
        If profileLabel.Length > 0 Then
            Dim profileRefusal As String = If(ownProfile,
                ConfigureOwnProfile(scene.Language, scene.Theme, ownSnapshot, chrome, resetManagerContext:=manager),
                ConfigureDisposableProfile(scene.Language, scene.Theme, chrome, resetManagerContext:=manager))
            If profileRefusal IsNot Nothing Then
                RestoreOwnProfile(ownSnapshot)
                CaptureRequest.AppendResult(req.ResultFile, outPath, "error", profileRefusal)
                Return
            End If
            verifiedLanguage = scene.Language
            verifiedTheme = scene.Theme
        End If

        Dim cursorBackup As NativeCapture.NativePoint? = Nothing
        Dim captureDetail As String = Nothing
        Dim workersBefore As Dictionary(Of Integer, DateTime) = If(manager, ShareWorkerSnapshot(ownSession), Nothing)
        Try
            Using startedProcess As Process = StartProgram(start, procNames, ownSession)
                Dim hwnd As IntPtr = IntPtr.Zero
                Dim intermediateHwnd As IntPtr = IntPtr.Zero
                Dim overlayToClose As IntPtr = IntPtr.Zero
                Try
                    Dim rtl As Boolean = CultureInfo.GetCultureInfo(scene.Language).TextInfo.IsRightToLeft
                    Dim bmp As BitmapSource = Nothing
                    Dim targetKind As ProductRoute.RouteTargetKind? = If(route IsNot Nothing, CType(route.TargetKind, ProductRoute.RouteTargetKind?), Nothing)

                    If Not targetKind.HasValue Then
                        hwnd = TopWindowOf(startedProcess.Id, LandingTimeoutMs,
                                           Function(candidate) ShowsProductPage(candidate, req.Window, entryId, singlePage))
                        If hwnd = IntPtr.Zero Then
                            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                            Return
                        End If
                        Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                        If scaleRefusal IsNot Nothing Then
                            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                            Return
                        End If
                        bmp = GrabLoaded(hwnd, rtl)
                    Else
                        Select Case targetKind.Value
                            Case ProductRoute.RouteTargetKind.Dialog, ProductRoute.RouteTargetKind.DialogState
                                hwnd = OpenRouteDialog(startedProcess.Id, route, scene.Language, intermediateHwnd)
                                Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                                If scaleRefusal IsNot Nothing Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                                    Return
                                End If
                                If targetKind.Value = ProductRoute.RouteTargetKind.DialogState Then
                                    Dim stepFailure As String = ""
                                    If Not RunPostStepsOnWindow(startedProcess.Id, hwnd, route.PostSteps, cursorBackup, stepFailure) Then
                                        CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"post-steps failed for {req.Window}/{entryId} ({scene.State}): {stepFailure}")
                                        Return
                                    End If
                                    Thread.Sleep(300)
                                End If
                                bmp = GrabLoaded(hwnd, rtl)

                            Case ProductRoute.RouteTargetKind.Page
                                Dim landed As IntPtr = IntPtr.Zero
                                Dim hostWindow As IntPtr = TopWindowOf(startedProcess.Id, LandingTimeoutMs,
                                    Function(candidate)
                                        If AutomationIdOf(candidate) <> route.HostWindow Then Return False
                                        landed = candidate
                                        Return RouteControl(candidate, route.Steps(0)) IsNot Nothing
                                    End Function)
                                If hostWindow = IntPtr.Zero Then
                                    Dim why As String = If(landed = IntPtr.Zero, "the window did not show", DescribeCarriers(landed, route.Steps(0)))
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"{route.HostWindow} did not show enabled control {route.Steps(0).AutomationId} ({why})")
                                    Return
                                End If
                                RunRouteSteps(startedProcess.Id, hostWindow, route.Steps)
                                hwnd = TopWindowOf(startedProcess.Id, LandingTimeoutMs,
                                                   Function(candidate) candidate = hostWindow AndAlso ShowsProductPage(candidate, req.Window, entryId, singlePage))
                                If hwnd = IntPtr.Zero Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                                    Return
                                End If
                                Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                                If scaleRefusal IsNot Nothing Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                                    Return
                                End If
                                bmp = GrabLoaded(hwnd, rtl)

                            Case ProductRoute.RouteTargetKind.PageOverlay
                                hwnd = TopWindowOf(startedProcess.Id, LandingTimeoutMs,
                                                   Function(candidate) ShowsProductPage(candidate, req.Window, entryId, singlePage))
                                If hwnd = IntPtr.Zero Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                                    Return
                                End If
                                Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                                If scaleRefusal IsNot Nothing Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                                    Return
                                End If
                                NativeCapture.SetForegroundWindow(hwnd)
                                Thread.Sleep(150)
                                Dim stepFailure As String = ""
                                Dim before As List(Of IntPtr) = VisibleWindowsOf(startedProcess.Id)
                                If Not RunPostStepsOnWindow(startedProcess.Id, hwnd, route.PostSteps, cursorBackup, stepFailure) Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"post-steps failed for {req.Window}/{entryId} ({scene.State}): {stepFailure}")
                                    Return
                                End If
                                Dim popupHwnd As IntPtr = FindPopupWindow(startedProcess.Id, before, route.OverlayKind)
                                If popupHwnd = IntPtr.Zero Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the popup did not open for {req.Window}/{entryId} ({scene.State}); the window {If(NativeCapture.GetForegroundWindow() = hwnd, "held", "did not hold")} the foreground; {DescribeForeground()}; {DescribeHover(startedProcess.Id, before)}")
                                    Return
                                End If
                                If route.OverlayKind = ProductRoute.OverlayPopupKind.Menu Then overlayToClose = popupHwnd
                                Thread.Sleep(150)
                                bmp = GrabComposite(hwnd, New IntPtr() {popupHwnd}, rtl, clipToBase:=False)

                            Case ProductRoute.RouteTargetKind.Window
                                Dim buttonName As String = LocalizedViewerText(route.ChromeButtonKey, scene.Language)
                                hwnd = OpenViewerKitWindow(startedProcess.Id, route.ChromePanel, buttonName, route.Window)
                                If hwnd = IntPtr.Zero Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                                    Return
                                End If
                                Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                                If scaleRefusal IsNot Nothing Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                                    Return
                                End If
                                bmp = GrabLoaded(hwnd, rtl)

                            Case ProductRoute.RouteTargetKind.ViewerSurface
                                hwnd = WaitForViewerWithChrome(startedProcess.Id)
                                If hwnd = IntPtr.Zero Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"the started program did not show {req.Window}/{entryId}")
                                    Return
                                End If
                                Dim scaleRefusal As String = MoveToScale(hwnd, scene.ScalePercent)
                                If scaleRefusal IsNot Nothing Then
                                    CaptureRequest.AppendResult(req.ResultFile, outPath, "error", scaleRefusal)
                                    Return
                                End If
                                Thread.Sleep(600)
                                Dim overlays As List(Of IntPtr) = CollectVisibleOverlays(startedProcess.Id, hwnd)
                                bmp = GrabComposite(hwnd, overlays, rtl, clipToBase:=True)
                        End Select
                    End If

                    If bmp Is Nothing Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"{req.Window}/{entryId} still shows its loading placeholder or could not be grabbed")
                        Return
                    End If
                    Dim subjectWindow As String = If(isDialog, "", req.Window)
                    Dim refusal As String = ProductRenderRefusal(bmp, subjectWindow)
                    If refusal IsNot Nothing Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "blank", refusal)
                        Return
                    End If

                    ' The registry value says what was asked; the picture says what the program drew. A dark window
                    ' that renders light (or the reverse) is not attested as the requested theme.
                    Dim skipThemeCheck As Boolean = (route IsNot Nothing AndAlso route.TargetKind = ProductRoute.RouteTargetKind.ViewerSurface)
                    If profileLabel.Length > 0 AndAlso Not skipThemeCheck Then
                        Dim themeRefusal As String = ThemeRenderRefusal(scene.Theme, ThemeLuminance(bmp, subjectWindow))
                        If themeRefusal IsNot Nothing Then
                            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", themeRefusal)
                            Return
                        End If
                    End If

                    Dim actualScale As Integer = ScaleOfDpi(NativeCapture.GetDpiForWindow(hwnd))
                    If actualScale <> scene.ScalePercent Then
                        CaptureRequest.AppendResult(req.ResultFile, outPath, "error", $"target display scale changed to {actualScale}% during capture")
                        Return
                    End If
                    PageRenderer.Save(bmp, outPath)
                    Dim buildNumber As String = ReadExeBuildNumber(exe)
                    WriteSidecar(outPath, "product-exe", profileLabel, req, scene, entryId, bmp.PixelWidth, bmp.PixelHeight,
                                 language:=verifiedLanguage, theme:=verifiedTheme, buildNumber:=buildNumber)
                    captureDetail = $"pid={startedProcess.Id} target={req.Window}/{entryId} automationId={AutomationIdOf(hwnd)} scale={actualScale}%"
                Finally
                    If cursorBackup.HasValue Then
                        NativeCapture.SetCursorPos(cursorBackup.Value.X, cursorBackup.Value.Y)
                    End If
                    If overlayToClose <> IntPtr.Zero Then
                        NativeCapture.PostMessageW(overlayToClose, &H1FUI, IntPtr.Zero, IntPtr.Zero)
                        NativeCapture.PostMessageW(overlayToClose, &H10UI, IntPtr.Zero, IntPtr.Zero)
                    End If
                    If Not startedProcess.HasExited Then
                        ' A routed modal dialog or modal kit window is closed through WM_CLOSE before the program exits.
                        Dim shouldCloseHwnd As Boolean = route IsNot Nothing AndAlso hwnd <> IntPtr.Zero AndAlso
                            (route.TargetKind = ProductRoute.RouteTargetKind.Dialog OrElse
                             route.TargetKind = ProductRoute.RouteTargetKind.DialogState OrElse
                             route.TargetKind = ProductRoute.RouteTargetKind.Window)
                        If shouldCloseHwnd Then
                            NativeCapture.PostMessageW(hwnd, &H10UI, IntPtr.Zero, IntPtr.Zero)
                            Dim closeDeadline As Long = Environment.TickCount64 + 2000L
                            While Environment.TickCount64 < closeDeadline AndAlso NativeCapture.IsWindowVisible(hwnd)
                                Thread.Sleep(50)
                            End While
                        End If
                        Dim intermediateBlocked As Boolean = False
                        If intermediateHwnd <> IntPtr.Zero AndAlso NativeCapture.IsWindowVisible(intermediateHwnd) Then
                            NativeCapture.PostMessageW(intermediateHwnd, &H10UI, IntPtr.Zero, IntPtr.Zero)
                            Dim intermediateDeadline As Long = Environment.TickCount64 + 600L
                            While Environment.TickCount64 < intermediateDeadline AndAlso NativeCapture.IsWindowVisible(intermediateHwnd)
                                Thread.Sleep(50)
                            End While
                            intermediateBlocked = NativeCapture.IsWindowVisible(intermediateHwnd)
                        End If
                        If manager Then
                            Try
                                Dim quitInfo As New ProcessStartInfo(exe) With {
                                    .UseShellExecute = False,
                                    .CreateNoWindow = True,
                                    .WorkingDirectory = Path.GetDirectoryName(exe)}
                                quitInfo.ArgumentList.Add("quit")
                                Using quitProc As Process = Process.Start(quitInfo)
                                    ' A helper that hangs must not live on into the next route's single instance.
                                    If quitProc IsNot Nothing AndAlso Not quitProc.WaitForExit(3000) Then
                                        quitProc.Kill()
                                        quitProc.WaitForExit(2000)
                                    End If
                                End Using
                            Catch
                            End Try
                            startedProcess.WaitForExit(5000)
                        End If
                        If Not startedProcess.HasExited Then
                            If Not intermediateBlocked Then
                                startedProcess.CloseMainWindow()
                                startedProcess.WaitForExit(10000)
                            End If
                            If Not startedProcess.HasExited Then
                                startedProcess.Kill()
                                startedProcess.WaitForExit(2000)
                            End If
                        End If
                    End If
                End Try
            End Using
        Catch ex As Exception
            CaptureRequest.AppendResult(req.ResultFile, outPath, "error", ex.Message)
            Return
        Finally
            ' After the program has exited (it may rewrite its settings while closing): the owner's values go back.
            RestoreOwnProfile(ownSnapshot)
            ' The share worker the Companion started for this capture stays alive after the Companion exits: stop it here.
            If manager Then StopShareWorkersStartedSince(workersBefore, Path.Combine(Path.GetDirectoryName(exe), "companion"), ownSession)
        End Try

        Dim restoration As String = If(ownSnapshot IsNot Nothing, "verified",
                                       If(disposableProfile.Length > 0, "disposable-profile", "no-capture-settings-written"))
        CaptureRequest.AppendResult(req.ResultFile, outPath, "ok", $"{captureDetail} profileRestoration={restoration}")
    End Sub

    ''' <summary>
    ''' Identifies the failed step when the started program cannot reach the requested dialog.
    ''' </summary>
    Private Shared Function OpenRouteDialog(processId As Integer, route As ProductRoute, language As String,
                                            ByRef intermediateHwnd As IntPtr) As IntPtr
        If route.NeedsViewerChrome Then
            If WaitForViewerWithChrome(processId) = IntPtr.Zero Then
                Throw New InvalidOperationException("Main_Form did not show viewer chrome panels")
            End If
            Dim buttonName As String = LocalizedViewerText(route.ChromeButtonKey, language)
            If String.Equals(route.HostWindow, "Main_Form", StringComparison.Ordinal) Then
                If Not PressViewerChromeButton(processId, route.ChromePanel, buttonName) Then
                    Throw New InvalidOperationException($"could not press chrome button {route.ChromeButtonKey} on {route.ChromePanel}")
                End If
                Dim mainDialog = TopWindowOf(processId, DialogTimeoutMs, Function(candidate) AutomationIdOf(candidate) = route.DialogId)
                If mainDialog = IntPtr.Zero Then
                    Throw New InvalidOperationException($"dialog {route.DialogId} did not show after pressing {route.ChromeButtonKey}")
                End If
                Return mainDialog
            End If
            intermediateHwnd = OpenViewerKitWindow(processId, route.ChromePanel, buttonName, route.HostWindow)
            If intermediateHwnd = IntPtr.Zero Then
                Throw New InvalidOperationException($"{route.HostWindow} did not open from {route.ChromePanel}/{route.ChromeButtonKey}")
            End If
            RunRouteSteps(processId, intermediateHwnd, route.Steps)
            Dim kitDialog = TopWindowOf(processId, DialogTimeoutMs, Function(candidate) AutomationIdOf(candidate) = route.DialogId)
            If kitDialog = IntPtr.Zero Then
                Throw New InvalidOperationException($"dialog {route.DialogId} did not show after invoking {route.Steps.Last().AutomationId}")
            End If
            Return kitDialog
        End If

        Dim landed As IntPtr = IntPtr.Zero
        Dim hostWindow As IntPtr = TopWindowOf(processId, LandingTimeoutMs,
            Function(candidate)
                If AutomationIdOf(candidate) <> route.HostWindow Then Return False
                landed = candidate
                Return RouteControl(candidate, route.Steps(0)) IsNot Nothing
            End Function)
        If hostWindow = IntPtr.Zero Then
            Dim why As String = If(landed = IntPtr.Zero, "the window did not show", DescribeCarriers(landed, route.Steps(0)))
            Throw New InvalidOperationException($"{route.HostWindow} did not show enabled control {route.Steps(0).AutomationId} ({why})")
        End If

        RunRouteSteps(processId, hostWindow, route.Steps)

        Dim dialog = TopWindowOf(processId, DialogTimeoutMs, Function(candidate) AutomationIdOf(candidate) = route.DialogId)
        If dialog = IntPtr.Zero Then Throw New InvalidOperationException($"dialog {route.DialogId} did not show after invoking {route.Steps.Last().AutomationId}")
        Return dialog
    End Function

    Private Shared Sub RunRouteSteps(processId As Integer, hostWindow As IntPtr, steps As IReadOnlyList(Of ProductRoute.RouteStep))
        For i As Integer = 0 To steps.Count - 1
            Dim routeStep As ProductRoute.RouteStep = steps(i)
            If routeStep.Kind = ProductRoute.StepKind.SelectFirstListItem Then
                WaitUntilListLoaded(hostWindow)
            End If
            Dim control As AutomationElement = Nothing
            Dim startAt As Long = Environment.TickCount64
            Dim deadline As Long = startAt + If(routeStep.IfShown, OptionalStepTimeoutMs, StepTimeoutMs)
            Dim retriedExpander As Boolean = False
            While control Is Nothing AndAlso Environment.TickCount64 < deadline
                control = If(routeStep.Kind = ProductRoute.StepKind.InvokeMenu,
                             RouteMenuControl(processId, hostWindow, routeStep.AutomationId),
                             RouteControl(hostWindow, routeStep))
                If control Is Nothing Then
                    If Not retriedExpander AndAlso i > 0 AndAlso
                       steps(i - 1).AutomationId.StartsWith("expander:", StringComparison.Ordinal) AndAlso
                       Environment.TickCount64 >= startAt + 2500L Then
                        retriedExpander = True
                        Dim expander As AutomationElement = RouteControl(hostWindow, steps(i - 1))
                        If expander IsNot Nothing Then PressRouteControl(expander, steps(i - 1).Kind)
                    End If
                    Thread.Sleep(100)
                End If
            End While
            Dim stepLabel As String = ExpandStepAutomationId(routeStep.AutomationId)
            If control Is Nothing Then
                If routeStep.IfShown Then Continue For
                Throw New InvalidOperationException($"enabled control {stepLabel} did not show ({DescribeCarriers(hostWindow, routeStep)})")
            End If
            If Not PressRouteControl(control, routeStep.Kind) Then Throw New InvalidOperationException($"could not invoke {stepLabel}")
            If routeStep.Kind = ProductRoute.StepKind.SelectPage AndAlso stepLabel.StartsWith("place.", StringComparison.Ordinal) Then
                Thread.Sleep(250)
                WaitUntilListLoaded(hostWindow)
            ElseIf routeStep.Kind = ProductRoute.StepKind.SelectFirstListItem Then
                Thread.Sleep(200)
            End If
        Next
    End Sub

    Private Shared Sub WaitUntilListLoaded(hwnd As IntPtr)
        Dim deadline As Long = Environment.TickCount64 + StepTimeoutMs
        While ShowsLoadingPlaceholder(hwnd) AndAlso Environment.TickCount64 < deadline
            Thread.Sleep(100)
        End While
    End Sub

    Private Shared Function ExpandStepAutomationId(automationId As String) As String
        If String.Equals(automationId, ProductRoute.SampleDriveNodeToken, StringComparison.Ordinal) Then
            Return "place.drive.local:" & Path.GetPathRoot(EnsureSampleImage()).ToUpperInvariant()
        End If
        Return automationId
    End Function

    Private Shared Function AutomationIdOf(hwnd As IntPtr) As String
        Try
            Return AutomationElement.FromHandle(hwnd).Current.AutomationId
        Catch ex As ElementNotAvailableException
            Return ""
        End Try
    End Function

    ''' <summary>Says why a step found nothing to press: the ID is absent, or its carriers are disabled, off screen or several.</summary>
    Private Shared Function DescribeCarriers(window As IntPtr, routeStep As ProductRoute.RouteStep) As String
        Try
            Dim carriers As AutomationElementCollection = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants,
                New PropertyCondition(AutomationElement.AutomationIdProperty, ExpandStepAutomationId(routeStep.AutomationId)))
            If carriers.Count = 0 Then Return "no element carries the ID"
            Dim parts As New List(Of String)()
            For Each carrier As AutomationElement In carriers
                Dim state = carrier.Current
                parts.Add($"{state.ControlType.ProgrammaticName.Replace("ControlType.", "")} {If(state.IsEnabled, "enabled", "disabled")}{If(state.IsOffscreen, " off screen", "")}")
            Next
            Return $"carriers of the ID: {String.Join("; ", parts)}"
        Catch ex As ElementNotAvailableException
            Return "the window closed"
        End Try
    End Function

    ''' <summary>Focuses the one enabled control that is scrolled out of view, so the page scrolls to it and the next
    ''' poll finds it on screen.</summary>
    Private Shared Sub BringIntoView(root As AutomationElement, targetId As String, targetControlType As ControlType)
        Dim hidden As New AndCondition(
            New PropertyCondition(AutomationElement.AutomationIdProperty, targetId),
            New PropertyCondition(AutomationElement.ControlTypeProperty, targetControlType),
            New PropertyCondition(AutomationElement.IsOffscreenProperty, True),
            New PropertyCondition(AutomationElement.IsEnabledProperty, True))
        Dim matches As AutomationElementCollection = root.FindAll(TreeScope.Descendants, hidden)
        If matches.Count <> 1 Then Return
        Try
            matches(0).SetFocus()
        Catch ex As InvalidOperationException
            ' Not focusable: the step times out and says the control is off screen.
        End Try
    End Sub

    ''' <summary>
    ''' The one enabled, on-screen control of the right type that carries the step's automation ID inside the window,
    ''' else Nothing (several matches are as unusable as none: the capture would press the wrong one, unless the step
    ''' says they are copies of one command).
    ''' </summary>
    Friend Shared Function RouteControl(window As IntPtr, routeStep As ProductRoute.RouteStep) As AutomationElement
        Try
            Dim targetId As String = ExpandStepAutomationId(routeStep.AutomationId)
            Dim root As AutomationElement = AutomationElement.FromHandle(window)
            If routeStep.Kind = ProductRoute.StepKind.SelectFirstListItem Then
                Dim listCond As New AndCondition(
                    New PropertyCondition(AutomationElement.AutomationIdProperty, targetId),
                    New PropertyCondition(AutomationElement.IsOffscreenProperty, False))
                Dim lists As AutomationElementCollection = root.FindAll(TreeScope.Descendants, listCond)
                If lists.Count <> 1 Then Return Nothing
                ' A list draws its rows as list items, a table (DataGrid) as data items.
                Dim itemCond As New AndCondition(
                    New OrCondition(
                        New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                        New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem)),
                    New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                    New PropertyCondition(AutomationElement.IsEnabledProperty, True))
                Dim items As AutomationElementCollection = lists(0).FindAll(TreeScope.Descendants, itemCond)
                Return If(items.Count > 0, items(0), Nothing)
            End If
            Dim targetControlType As ControlType
            Select Case routeStep.Kind
                Case ProductRoute.StepKind.Invoke, ProductRoute.StepKind.Expand : targetControlType = ControlType.Button
                Case ProductRoute.StepKind.InvokeMenu : targetControlType = ControlType.MenuItem
                Case ProductRoute.StepKind.SelectPage : targetControlType = ControlType.ListItem
                Case ProductRoute.StepKind.Choose : targetControlType = ControlType.RadioButton
                Case Else : targetControlType = ControlType.CheckBox
            End Select
            Dim conditions As New AndCondition(
                New PropertyCondition(AutomationElement.AutomationIdProperty, targetId),
                New PropertyCondition(AutomationElement.ControlTypeProperty, targetControlType),
                New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                New PropertyCondition(AutomationElement.IsEnabledProperty, True))
            Dim found As AutomationElementCollection = root.FindAll(TreeScope.Descendants, conditions)
            If found.Count = 1 Then Return found(0)
            If found.Count > 1 AndAlso routeStep.AnyCopy Then
                Dim name As String = found(0).Current.Name
                For Each copy As AutomationElement In found
                    If Not String.Equals(copy.Current.Name, name, StringComparison.Ordinal) Then Return Nothing
                Next
                Return found(0)
            End If
            If found.Count = 0 Then BringIntoView(root, targetId, targetControlType)
            If found.Count = 0 AndAlso String.Equals(routeStep.AutomationId, ProductRoute.SampleDriveNodeToken, StringComparison.Ordinal) Then
                Dim driveCaption As String = Path.GetPathRoot(EnsureSampleImage()).TrimEnd("\"c, "/"c).ToUpperInvariant()
                Dim treeCond As New AndCondition(
                    New PropertyCondition(AutomationElement.AutomationIdProperty, "files.places"),
                    New PropertyCondition(AutomationElement.IsOffscreenProperty, False))
                Dim trees As AutomationElementCollection = root.FindAll(TreeScope.Descendants, treeCond)
                Dim searchRoot As AutomationElement = If(trees.Count = 1, trees(0), root)
                Dim driveCond As New AndCondition(
                    New PropertyCondition(AutomationElement.NameProperty, driveCaption),
                    New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                    New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                    New PropertyCondition(AutomationElement.IsEnabledProperty, True))
                Dim driveItems As AutomationElementCollection = searchRoot.FindAll(TreeScope.Descendants, driveCond)
                If driveItems.Count = 1 Then Return driveItems(0)
            End If
            If found.Count = 0 AndAlso routeStep.Kind = ProductRoute.StepKind.SelectPage Then
                Dim nodeCond As New AndCondition(
                    New PropertyCondition(AutomationElement.AutomationIdProperty, targetId),
                    New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                    New PropertyCondition(AutomationElement.IsEnabledProperty, True))
                Dim nodes As AutomationElementCollection = root.FindAll(TreeScope.Descendants, nodeCond)
                If nodes.Count = 1 Then
                    Dim walker As TreeWalker = TreeWalker.ControlViewWalker
                    Dim parent As AutomationElement = walker.GetParent(nodes(0))
                    Dim hops As Integer = 0
                    While parent IsNot Nothing AndAlso hops < 3
                        Dim pattern As Object = Nothing
                        If Equals(parent.Current.ControlType, ControlType.ListItem) AndAlso
                           parent.Current.IsEnabled AndAlso Not parent.Current.IsOffscreen AndAlso
                           parent.TryGetCurrentPattern(SelectionItemPattern.Pattern, pattern) Then
                            Return parent
                        End If
                        parent = walker.GetParent(parent)
                        hops += 1
                    End While
                End If
            End If
            Return Nothing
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
            If kind = ProductRoute.StepKind.SelectPage OrElse kind = ProductRoute.StepKind.SelectFirstListItem OrElse
               kind = ProductRoute.StepKind.Choose Then
                If Not control.TryGetCurrentPattern(SelectionItemPattern.Pattern, pattern) Then Return False
                Dim item As SelectionItemPattern = DirectCast(pattern, SelectionItemPattern)
                If Not item.Current.IsSelected Then item.Select()
                Return item.Current.IsSelected
            End If
            If kind = ProductRoute.StepKind.Expand Then
                If Not control.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, pattern) Then Return False
                Dim header As ExpandCollapsePattern = DirectCast(pattern, ExpandCollapsePattern)
                If header.Current.ExpandCollapseState <> ExpandCollapseState.Expanded Then header.Expand()
                Return header.Current.ExpandCollapseState = ExpandCollapseState.Expanded
            End If
            If Not control.TryGetCurrentPattern(TogglePattern.Pattern, pattern) Then Return False
            Dim toggle As TogglePattern = DirectCast(pattern, TogglePattern)
            If toggle.Current.ToggleState <> ToggleState.On Then toggle.Toggle()
            Return toggle.Current.ToggleState = ToggleState.On
        Catch ex As ElementNotAvailableException
            Return False
        End Try
    End Function

    ''' <summary>Replaces <see cref="ProductRoute.SampleImageToken"/> and <see cref="ProductRoute.SampleJpegToken"/> with deterministic fixture paths.</summary>
    Friend Shared Function ExpandRouteArguments(rawArguments As String()) As String()
        If rawArguments Is Nothing Then Return Nothing
        Dim expanded(rawArguments.Length - 1) As String
        For i As Integer = 0 To rawArguments.Length - 1
            If String.Equals(rawArguments(i), ProductRoute.SampleImageToken, StringComparison.Ordinal) Then
                expanded(i) = EnsureSampleImage()
            ElseIf String.Equals(rawArguments(i), ProductRoute.SampleJpegToken, StringComparison.Ordinal) Then
                expanded(i) = EnsureSampleJpeg()
            Else
                expanded(i) = rawArguments(i)
            End If
        Next
        Return expanded
    End Function

    ''' <summary>Creates a deterministic two-image fixture folder for live viewer routes (<c>files</c>, <c>editor</c>, <c>viewer</c>).</summary>
    Friend Shared Function EnsureSampleImage(Optional folder As String = Nothing) As String
        Dim dir As String = If(String.IsNullOrEmpty(folder),
                               Path.Combine(Path.GetTempPath(), "fms-capture-sample"),
                               folder)
        Directory.CreateDirectory(dir)
        Dim primary As String = Path.Combine(dir, "sample.png")
        Dim secondary As String = Path.Combine(dir, "sample-2.png")
        WriteDeterministicSampleImage(primary, System.Drawing.Imaging.ImageFormat.Png, System.Drawing.Color.FromArgb(42, 108, 178), System.Drawing.Color.FromArgb(236, 184, 52))
        WriteDeterministicSampleImage(secondary, System.Drawing.Imaging.ImageFormat.Png, System.Drawing.Color.FromArgb(56, 134, 92), System.Drawing.Color.FromArgb(214, 102, 72))
        Return primary
    End Function

    ''' <summary>Creates a deterministic JPEG fixture file for live editor JPEG confirmation routes.</summary>
    Friend Shared Function EnsureSampleJpeg(Optional folder As String = Nothing) As String
        Dim dir As String = If(String.IsNullOrEmpty(folder),
                               Path.Combine(Path.GetTempPath(), "fms-capture-sample-jpeg"),
                               folder)
        Directory.CreateDirectory(dir)
        Dim primary As String = Path.Combine(dir, "sample.jpg")
        WriteDeterministicSampleImage(primary, System.Drawing.Imaging.ImageFormat.Jpeg, System.Drawing.Color.FromArgb(42, 108, 178), System.Drawing.Color.FromArgb(236, 184, 52))
        Return primary
    End Function

    Private Shared Sub WriteDeterministicSampleImage(targetPath As String, format As System.Drawing.Imaging.ImageFormat,
                                                    accentColor As System.Drawing.Color, secondaryColor As System.Drawing.Color)
        Using bmp As New System.Drawing.Bitmap(320, 240, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
            Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(bmp)
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias
                g.Clear(System.Drawing.Color.FromArgb(236, 238, 242))
                Using borderPen As New System.Drawing.Pen(System.Drawing.Color.FromArgb(160, 168, 180), 2.0F)
                    g.DrawRectangle(borderPen, 8, 8, 304, 224)
                End Using
                Using accentBrush As New System.Drawing.SolidBrush(accentColor)
                    g.FillRectangle(accentBrush, 36, 40, 128, 128)
                End Using
                Using secondaryBrush As New System.Drawing.SolidBrush(secondaryColor)
                    g.FillEllipse(secondaryBrush, 152, 72, 132, 132)
                End Using
            End Using
            bmp.Save(targetPath, format)
        End Using
    End Sub

    Private Shared Function LocalizedViewerText(key As String, language As String) As String
        If String.IsNullOrEmpty(key) Then Return ""
        Using SceneLanguage.Apply(language)
            Return Global.fmsl.Localization.T(key)
        End Using
    End Function

    Private Shared Function RunPostStepsOnWindow(processId As Integer, hwnd As IntPtr,
                                                 steps As IReadOnlyList(Of ProductRoute.RouteStep),
                                                 ByRef cursorBackup As NativeCapture.NativePoint?,
                                                 ByRef failure As String) As Boolean
        If steps Is Nothing Then Return True
        For Each routeStep As ProductRoute.RouteStep In steps
            Dim control As AutomationElement = Nothing
            Dim deadline As Long = Environment.TickCount64 + StepTimeoutMs
            While control Is Nothing AndAlso Environment.TickCount64 < deadline
                If routeStep.Kind = ProductRoute.StepKind.InvokeMenu Then
                    control = RouteMenuControl(processId, hwnd, routeStep.AutomationId)
                ElseIf routeStep.Kind = ProductRoute.StepKind.Hover Then
                    control = RouteControl(hwnd, New ProductRoute.RouteStep(routeStep.AutomationId, ProductRoute.StepKind.Invoke))
                Else
                    control = RouteControl(hwnd, routeStep)
                End If
                If control Is Nothing Then Thread.Sleep(100)
            End While
            If control Is Nothing Then
                failure = $"no single usable '{routeStep.AutomationId}' in window {DescribeMatches(hwnd, routeStep.AutomationId)}"
                Return False
            End If
            If routeStep.Kind = ProductRoute.StepKind.Hover Then
                Dim pt As NativeCapture.NativePoint
                If Not cursorBackup.HasValue AndAlso NativeCapture.GetCursorPos(pt) Then
                    cursorBackup = pt
                End If
                ' Taken only now, after the control was found: taken before the lookup, the window listed nothing but
                ' its title bar buttons (FMSWIN-0597).
                TakeForeground(hwnd)
                Thread.Sleep(350)
                If Not HoverOver(control) Then
                    failure = $"'{routeStep.AutomationId}' has no rectangle to hover"
                    Return False
                End If
            ElseIf Not PressRouteControl(control, routeStep.Kind) Then
                failure = $"'{routeStep.AutomationId}' refused the press"
                Return False
            End If
        Next
        Return True
    End Function

    ''' <summary>
    ''' Brings the pointer onto a control from beside it and nudges it there: placing the pointer raises no tooltip by
    ''' itself, the program waits for pointer input. Read and moved in physical pixels, the window may stand on a monitor
    ''' of another scale (FMSWIN-0597).
    ''' </summary>
    Private Shared Function HoverOver(control As AutomationElement) As Boolean
        Dim previous As IntPtr = NativeCapture.SetThreadDpiAwarenessContext(New IntPtr(-4))
        Try
            Dim rect As Rect = control.Current.BoundingRectangle
            If rect.IsEmpty OrElse rect.Width <= 0 OrElse rect.Height <= 0 Then Return False
            Dim cx As Integer = CInt(Math.Round(rect.Left + rect.Width / 2.0))
            Dim cy As Integer = CInt(Math.Round(rect.Top + rect.Height / 2.0))
            NativeCapture.SetCursorPos(cx - 60, cy + 60)
            Thread.Sleep(200)
            NativeCapture.SetCursorPos(cx - 2, cy)
            Thread.Sleep(50)
            NativeCapture.SetCursorPos(cx, cy)
            For Each delta As Integer In New Integer() {1, -1, 2, -2}
                NativeCapture.mouse_event(NativeCapture.MouseEventMove, delta, 0, 0UI, UIntPtr.Zero)
                Thread.Sleep(40)
            Next
            Return True
        Catch ex As ElementNotAvailableException
            Return False
        Finally
            If previous <> IntPtr.Zero Then NativeCapture.SetThreadDpiAwarenessContext(previous)
        End Try
    End Function

    ''' <summary>Who holds the foreground: what names the thief when a tooltip did not open.</summary>
    Private Shared Function DescribeForeground() As String
        Dim holder As IntPtr = NativeCapture.GetForegroundWindow()
        If holder = IntPtr.Zero Then Return "no window is in the foreground"
        Dim pid As UInteger = 0UI
        NativeCapture.GetWindowThreadProcessId(holder, pid)
        Try
            Using owner As Process = Process.GetProcessById(CInt(pid))
                Dim window As AutomationElement = AutomationElement.FromHandle(holder)
                Return $"foreground is '{window.Current.Name}' {window.Current.ClassName} of {owner.ProcessName} ({pid})"
            End Using
        Catch ex As Exception When TypeOf ex Is ElementNotAvailableException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Return $"foreground belongs to process {pid}, which is gone"
        End Try
    End Function

    ''' <summary>What a popup that did not open left behind: the element under the pointer and the new windows.</summary>
    Private Shared Function DescribeHover(processId As Integer, before As ICollection(Of IntPtr)) As String
        Try
            Dim pointer As NativeCapture.NativePoint
            NativeCapture.GetCursorPos(pointer)
            Dim under As AutomationElement = AutomationElement.FromPoint(New Point(pointer.X, pointer.Y))
            Dim added As New List(Of String)()
            For Each candidate As IntPtr In VisibleWindowsOf(processId)
                If before.Contains(candidate) Then Continue For
                Dim window As AutomationElement = AutomationElement.FromHandle(candidate)
                added.Add($"{window.Current.ControlType.ProgrammaticName} {window.Current.ClassName}")
            Next
            Return $"pointer {pointer.X},{pointer.Y} over '{under.Current.AutomationId}' {under.Current.ControlType.ProgrammaticName} of process {under.Current.ProcessId} (program {processId}); new windows: {String.Join("; ", added)}"
        Catch ex As ElementNotAvailableException
            Return "the pointer's target is gone"
        End Try
    End Function

    ''' <summary>What a failed step saw: the window it searched and every element that carries the ID there.</summary>
    Private Shared Function DescribeMatches(hwnd As IntPtr, automationId As String) As String
        Try
            Dim window As AutomationElement = AutomationElement.FromHandle(hwnd)
            Dim found As AutomationElementCollection = window.FindAll(
                TreeScope.Descendants, New PropertyCondition(AutomationElement.AutomationIdProperty, automationId))
            Dim seen As New List(Of String)()
            For Each item As AutomationElement In found
                seen.Add($"{item.Current.ControlType.ProgrammaticName} offscreen={item.Current.IsOffscreen} enabled={item.Current.IsEnabled}")
            Next
            Dim ids As New List(Of String)()
            For Each item As AutomationElement In window.FindAll(
                    TreeScope.Descendants, New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                If item.Current.AutomationId.Length > 0 AndAlso ids.Count < 40 Then ids.Add(item.Current.AutomationId)
            Next
            Return $"'{window.Current.AutomationId}' at {window.Current.BoundingRectangle}: {found.Count} match(es) {String.Join("; ", seen)}; buttons: {String.Join(" ", ids)}"
        Catch ex As ElementNotAvailableException
            Return "that is gone"
        End Try
    End Function

    ''' <summary>
    ''' Gives the host window the real foreground: a tooltip opens only on the active window, and a test host started
    ''' from a background shell is refused a bare SetForegroundWindow. A lone Alt press and the shared input queue lift
    ''' that lock; nothing else is typed.
    ''' </summary>
    Private Shared Sub TakeForeground(hwnd As IntPtr)
        ' A lone Alt press into a window that is already active opens its system menu mode, and no tooltip opens there.
        If NativeCapture.GetForegroundWindow() = hwnd Then Return
        ' The lock is not always lifted by the first try on the stage desktop, so it is asked a few times.
        For attempt As Integer = 1 To 5
            Dim unused As UInteger = 0UI
            Dim other As UInteger = NativeCapture.GetWindowThreadProcessId(NativeCapture.GetForegroundWindow(), unused)
            Dim mine As UInteger = NativeCapture.GetCurrentThreadId()
            NativeCapture.keybd_event(NativeCapture.VkAlt, CByte(0), 0UI, UIntPtr.Zero)
            NativeCapture.keybd_event(NativeCapture.VkAlt, CByte(0), NativeCapture.KeyEventUp, UIntPtr.Zero)
            Dim attached As Boolean = other <> 0UI AndAlso other <> mine AndAlso NativeCapture.AttachThreadInput(mine, other, True)
            NativeCapture.BringWindowToTop(hwnd)
            NativeCapture.SetForegroundWindow(hwnd)
            If attached Then NativeCapture.AttachThreadInput(mine, other, False)
            If NativeCapture.GetForegroundWindow() = hwnd Then Return
            Thread.Sleep(300)
        Next
        ClickCaption(hwnd)
    End Sub

    ''' <summary>
    ''' The last resort of <see cref="TakeForeground"/>: a click on the middle of the title bar activates a window the
    ''' foreground lock refuses to hand over. The window is raised first so the click cannot land on another one.
    ''' </summary>
    Private Shared Sub ClickCaption(hwnd As IntPtr)
        Const NoMoveNoSize As UInteger = &H3UI
        Dim previous As IntPtr = NativeCapture.SetThreadDpiAwarenessContext(New IntPtr(-4))
        Try
            Dim frame As System.Drawing.Rectangle = GetVisibleWindowRect(hwnd)
            If frame.Width <= 0 OrElse frame.Height <= 0 Then Return
            NativeCapture.SetWindowPos(hwnd, New IntPtr(-1), 0, 0, 0, 0, NoMoveNoSize)
            NativeCapture.SetCursorPos(frame.Left + frame.Width \ 2, frame.Top + 10)
            NativeCapture.mouse_event(NativeCapture.MouseEventLeftDown, 0, 0, 0UI, UIntPtr.Zero)
            NativeCapture.mouse_event(NativeCapture.MouseEventLeftUp, 0, 0, 0UI, UIntPtr.Zero)
            Thread.Sleep(300)
            NativeCapture.SetWindowPos(hwnd, New IntPtr(-2), 0, 0, 0, 0, NoMoveNoSize)
        Finally
            If previous <> IntPtr.Zero Then NativeCapture.SetThreadDpiAwarenessContext(previous)
        End Try
    End Sub

    ''' <summary>The process's visible top-level windows right now: what a popup opened afterwards is told apart from.</summary>
    Private Shared Function VisibleWindowsOf(processId As Integer) As List(Of IntPtr)
        Dim found As New List(Of IntPtr)()
        NativeCapture.EnumWindows(
            Function(hwnd, lParam)
                Dim pid As UInteger = 0UI
                NativeCapture.GetWindowThreadProcessId(hwnd, pid)
                If CInt(pid) = processId AndAlso NativeCapture.IsWindowVisible(hwnd) Then found.Add(hwnd)
                Return True
            End Function, IntPtr.Zero)
        Return found
    End Function

    ''' <summary>
    ''' The popup the post steps opened: a window of the process that was not visible before them and holds a menu or a
    ''' tooltip. The windows are listed by Win32, not from the UI Automation root: an owned popup sits inside its owner's
    ''' UIA subtree, so a search from the root answered with the owner and composited it over the page (FMSWIN-0597).
    ''' </summary>
    Private Shared Function FindPopupWindow(processId As Integer, before As ICollection(Of IntPtr),
                                            overlayKind As ProductRoute.OverlayPopupKind) As IntPtr
        Dim deadline As Long = Environment.TickCount64 + If(overlayKind = ProductRoute.OverlayPopupKind.ToolTip, 4000L, CLng(StepTimeoutMs))
        While Environment.TickCount64 < deadline
            Try
                For Each candidate As IntPtr In VisibleWindowsOf(processId)
                    If before.Contains(candidate) Then Continue For
                    Try
                        Dim topWindow As AutomationElement = AutomationElement.FromHandle(candidate)
                        If overlayKind = ProductRoute.OverlayPopupKind.Menu Then
                            Dim menuCond As New OrCondition(
                                New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Menu),
                                New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem))
                            If Equals(topWindow.Current.ControlType, ControlType.Menu) OrElse
                               topWindow.FindFirst(TreeScope.Descendants, menuCond) IsNot Nothing Then
                                Return candidate
                            End If
                        ElseIf overlayKind = ProductRoute.OverlayPopupKind.ToolTip Then
                            Dim tipCond As New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolTip)
                            If Equals(topWindow.Current.ControlType, ControlType.ToolTip) OrElse
                               topWindow.FindFirst(TreeScope.Descendants, tipCond) IsNot Nothing Then
                                Return candidate
                            End If
                        End If
                    Catch ex As ElementNotAvailableException
                    End Try
                Next
            Catch ex As ElementNotAvailableException
            End Try
            Thread.Sleep(100)
        End While
        Return IntPtr.Zero
    End Function

    Private Shared Function PressViewerChromeButton(processId As Integer, chromePanel As String, buttonName As String) As Boolean
        Dim deadline As Long = Environment.TickCount64 + LandingTimeoutMs
        While Environment.TickCount64 < deadline
            Dim panelHwnd As IntPtr = TopWindowOf(processId, 1000, Function(c) AutomationIdOf(c) = chromePanel)
            If panelHwnd <> IntPtr.Zero Then
                Try
                    ' Drawn toolbar items implement the MSAA action. The UIA proxy can enumerate them but fail to invoke.
                    If MsaaButton.TryPress(panelHwnd, buttonName) Then Return True
                    Dim btnCond As New AndCondition(
                        New PropertyCondition(AutomationElement.NameProperty, buttonName),
                        New PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                        New PropertyCondition(AutomationElement.IsOffscreenProperty, False),
                        New PropertyCondition(AutomationElement.IsEnabledProperty, True))
                    Dim found As AutomationElementCollection = AutomationElement.FromHandle(panelHwnd).FindAll(TreeScope.Descendants, btnCond)
                    If found.Count = 1 AndAlso PressRouteControl(found(0), ProductRoute.StepKind.Invoke) Then Return True
                Catch ex As ElementNotAvailableException
                End Try
            End If
            Thread.Sleep(150)
        End While
        Return False
    End Function

    Private Shared Function OpenViewerKitWindow(processId As Integer, chromePanel As String,
                                                buttonName As String, targetWindowId As String) As IntPtr
        If Not PressViewerChromeButton(processId, chromePanel, buttonName) Then Return IntPtr.Zero
        Return TopWindowOf(processId, LandingTimeoutMs, Function(candidate) AutomationIdOf(candidate) = targetWindowId)
    End Function

    Private Shared Function WaitForViewerWithChrome(processId As Integer) As IntPtr
        Dim mainHwnd As IntPtr = TopWindowOf(processId, LandingTimeoutMs, Function(c) AutomationIdOf(c) = "Main_Form")
        If mainHwnd = IntPtr.Zero Then Return IntPtr.Zero
        Dim requiredPanels As String() = {"chrome_Row1", "chrome_Row2", "chrome_Status", "chrome_WindowControls"}
        Dim deadline As Long = Environment.TickCount64 + LandingTimeoutMs
        While Environment.TickCount64 < deadline
            Dim allVisible As Boolean = True
            For Each panelName As String In requiredPanels
                If TopWindowOf(processId, 100, Function(c) AutomationIdOf(c) = panelName) = IntPtr.Zero Then
                    allVisible = False
                    Exit For
                End If
            Next
            If allVisible Then Return mainHwnd
            Thread.Sleep(100)
        End While
        Return IntPtr.Zero
    End Function

    Private Shared Function GetVisibleWindowRect(hwnd As IntPtr) As System.Drawing.Rectangle
        Dim windowRect As NativeCapture.NativeRect
        Dim frame As NativeCapture.NativeRect
        Dim previous As IntPtr = NativeCapture.SetThreadDpiAwarenessContext(New IntPtr(-4))
        Try
            If Not NativeCapture.GetWindowRect(hwnd, windowRect) Then Return System.Drawing.Rectangle.Empty
            Dim hr As Integer = NativeCapture.DwmGetWindowAttribute(hwnd, 9, frame, Marshal.SizeOf(Of NativeCapture.NativeRect)())
            If hr <> 0 OrElse frame.Right <= frame.Left OrElse frame.Bottom <= frame.Top Then frame = windowRect
        Finally
            If previous <> IntPtr.Zero Then NativeCapture.SetThreadDpiAwarenessContext(previous)
        End Try
        Return New System.Drawing.Rectangle(frame.Left, frame.Top, frame.Right - frame.Left, frame.Bottom - frame.Top)
    End Function

    Private Shared Function CollectVisibleOverlays(processId As Integer, baseHwnd As IntPtr) As List(Of IntPtr)
        Dim baseRect As System.Drawing.Rectangle = GetVisibleWindowRect(baseHwnd)
        Dim topDown As New List(Of IntPtr)()
        Dim cur As IntPtr = NativeCapture.GetTopWindow(IntPtr.Zero)
        While cur <> IntPtr.Zero
            Dim pid As UInteger = 0UI
            NativeCapture.GetWindowThreadProcessId(cur, pid)
            If CInt(pid) = processId AndAlso cur <> baseHwnd AndAlso NativeCapture.IsWindowVisible(cur) Then
                Dim r As System.Drawing.Rectangle = GetVisibleWindowRect(cur)
                If r.Width > 0 AndAlso r.Height > 0 AndAlso (baseRect.IsEmpty OrElse r.IntersectsWith(baseRect)) Then
                    topDown.Add(cur)
                End If
            End If
            cur = NativeCapture.GetWindow(cur, 2UI) ' GW_HWNDNEXT
        End While
        topDown.Reverse() ' Paint bottom-to-top so ChromeInkWindow renders over ChromeHost.
        Return topDown
    End Function

    ''' <summary>Reads the FileVersion (falling back to ProductVersion) of a built executable, or "" when absent.</summary>
    Friend Shared Function ReadExeBuildNumber(exePath As String) As String
        If String.IsNullOrEmpty(exePath) OrElse Not File.Exists(exePath) Then Return ""
        Try
            Dim info As FileVersionInfo = FileVersionInfo.GetVersionInfo(exePath)
            If Not String.IsNullOrWhiteSpace(info.FileVersion) Then Return info.FileVersion.Trim()
            If Not String.IsNullOrWhiteSpace(info.ProductVersion) Then Return info.ProductVersion.Trim()
        Catch
        End Try
        Return ""
    End Function

    Friend Shared Function ProductArguments(windowId As String, pageId As String, manager As Boolean, isDialog As Boolean) As String()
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

    ''' <summary>
    ''' True when the window is the requested one and shows the requested page: a selected element carrying the page id
    ''' (on screen or not - the rail row of a page low in a long list stands below the fold), a visible non-selectable
    ''' one, or - for a single-page window, which draws no navigation - the window itself, whose one page the manifest
    ''' facts hold against the catalog.
    ''' </summary>
    Private Shared Function ShowsProductPage(hwnd As IntPtr, windowId As String, pageId As String, singlePage As Boolean) As Boolean
        Try
            Dim window As AutomationElement = AutomationElement.FromHandle(hwnd)
            If window Is Nothing OrElse window.Current.AutomationId <> windowId Then Return False
            If singlePage Then Return True
            Dim page As New PropertyCondition(AutomationElement.AutomationIdProperty, pageId)
            For Each element As AutomationElement In window.FindAll(TreeScope.Descendants, page)
                Dim selection As Object = Nothing
                If element.TryGetCurrentPattern(SelectionItemPattern.Pattern, selection) Then
                    If DirectCast(selection, SelectionItemPattern).Current.IsSelected Then Return True
                ElseIf Not element.Current.IsOffscreen Then
                    Return True
                End If
            Next
            Return False
        Catch ex As ElementNotAvailableException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' The window's picture: PrintWindow draws the whole window rectangle, the invisible resize borders included, and the
    ''' picture keeps the visible frame (the DWM extended frame bounds) cut out of it. Both rectangles are read in
    ''' physical pixels; a picture as large as the frame but taken from the window origin showed the left border as a
    ''' black strip (FMSWIN-0572).
    ''' </summary>
    Friend Shared Function Grab(hwnd As IntPtr, rightToLeft As Boolean) As BitmapSource
        Dim screenRect As System.Drawing.Rectangle
        Using bmp As System.Drawing.Bitmap = GrabRawBitmap(hwnd, rightToLeft, screenRect)
            If bmp Is Nothing Then Return Nothing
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

    Private Shared Function GrabRawBitmap(hwnd As IntPtr, flipX As Boolean,
                                          ByRef visibleScreenRect As System.Drawing.Rectangle) As System.Drawing.Bitmap
        visibleScreenRect = System.Drawing.Rectangle.Empty
        If hwnd = IntPtr.Zero Then Return Nothing
        Dim windowRect As NativeCapture.NativeRect
        Dim frame As NativeCapture.NativeRect
        Dim previous As IntPtr = NativeCapture.SetThreadDpiAwarenessContext(New IntPtr(-4))
        Try
            If Not NativeCapture.GetWindowRect(hwnd, windowRect) Then Return Nothing
            Dim hr As Integer = NativeCapture.DwmGetWindowAttribute(hwnd, 9, frame, Marshal.SizeOf(Of NativeCapture.NativeRect)())
            If hr <> 0 OrElse frame.Right <= frame.Left OrElse frame.Bottom <= frame.Top Then frame = windowRect
        Finally
            If previous <> IntPtr.Zero Then NativeCapture.SetThreadDpiAwarenessContext(previous)
        End Try
        Dim fullWidth As Integer = windowRect.Right - windowRect.Left
        Dim fullHeight As Integer = windowRect.Bottom - windowRect.Top
        If fullWidth <= 0 OrElse fullHeight <= 0 Then Return Nothing
        Dim visible As New System.Drawing.Rectangle(frame.Left - windowRect.Left, frame.Top - windowRect.Top,
                                                    frame.Right - frame.Left, frame.Bottom - frame.Top)
        visible.Intersect(New System.Drawing.Rectangle(0, 0, fullWidth, fullHeight))
        If visible.Width <= 0 OrElse visible.Height <= 0 Then Return Nothing
        visibleScreenRect = New System.Drawing.Rectangle(windowRect.Left + visible.Left, windowRect.Top + visible.Top,
                                                         visible.Width, visible.Height)

        Using full As New System.Drawing.Bitmap(fullWidth, fullHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
            Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(full)
                Dim hdc As IntPtr = g.GetHdc()
                Try
                    If Not NativeCapture.PrintWindow(hwnd, hdc, 2UI) Then
                        NativeCapture.PrintWindow(hwnd, hdc, 0UI)
                    End If
                Finally
                    g.ReleaseHdc(hdc)
                End Try
            End Using

            Dim cropped As System.Drawing.Bitmap = full.Clone(visible, full.PixelFormat)
            If flipX Then cropped.RotateFlip(System.Drawing.RotateFlipType.RotateNoneFlipX)
            Return cropped
        End Using
    End Function

    ''' <summary>
    ''' Composites a base window and one or more floating/popup windows (menus, tooltips, floating chrome) into one
    ''' physical-pixel image using each window's DWM screen bounds and <c>WS_EX_LAYOUTRTL</c> state.
    ''' </summary>
    Friend Shared Function GrabComposite(baseHwnd As IntPtr, overlayHwnds As IEnumerable(Of IntPtr),
                                         rightToLeft As Boolean, clipToBase As Boolean) As BitmapSource
        Dim baseRect As System.Drawing.Rectangle
        Using baseBmp As System.Drawing.Bitmap = GrabRawBitmap(baseHwnd, rightToLeft AndAlso NativeCapture.HasLayoutRtl(baseHwnd), baseRect)
            If baseBmp Is Nothing Then Return Nothing
            Dim layers As New List(Of (Rect As System.Drawing.Rectangle, Bitmap As System.Drawing.Bitmap))()
            Try
                If overlayHwnds IsNot Nothing Then
                    For Each ov As IntPtr In overlayHwnds
                        If ov = IntPtr.Zero OrElse ov = baseHwnd Then Continue For
                        Dim ovRect As System.Drawing.Rectangle
                        Dim ovBmp As System.Drawing.Bitmap = GrabRawBitmap(ov, rightToLeft AndAlso NativeCapture.HasLayoutRtl(ov), ovRect)
                        If ovBmp IsNot Nothing Then layers.Add((ovRect, ovBmp))
                    Next
                End If

                Dim canvas As System.Drawing.Rectangle = baseRect
                If Not clipToBase Then
                    For Each layer In layers
                        canvas = System.Drawing.Rectangle.Union(canvas, layer.Rect)
                    Next
                End If
                If canvas.Width <= 0 OrElse canvas.Height <= 0 Then Return Nothing

                Using composite As New System.Drawing.Bitmap(canvas.Width, canvas.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
                    Using g As System.Drawing.Graphics = System.Drawing.Graphics.FromImage(composite)
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver
                        g.DrawImageUnscaled(baseBmp, baseRect.Left - canvas.Left, baseRect.Top - canvas.Top)
                        For Each layer In layers
                            g.DrawImageUnscaled(layer.Bitmap, layer.Rect.Left - canvas.Left, layer.Rect.Top - canvas.Top)
                        Next
                    End Using
                    Dim hBitmap As IntPtr = composite.GetHbitmap()
                    Try
                        Dim src As BitmapSource = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())
                        src.Freeze()
                        Return src
                    Finally
                        NativeCapture.DeleteObject(hBitmap)
                    End Try
                End Using
            Finally
                For Each layer In layers
                    layer.Bitmap.Dispose()
                Next
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Grabs the window until two pictures taken 400 ms apart are identical (at most about 6 s), so a window still
    ''' repainting after a display-scale move is not captured half old, half new (FMSWIN-0572: the 100 % pictures kept
    ''' the 175 % frame right of the re-laid-out area). A window that never settles (an animation) gives its last picture.
    ''' </summary>
    Friend Shared Function GrabSettled(hwnd As IntPtr, rightToLeft As Boolean) As BitmapSource
        Dim deadline As Long = Environment.TickCount64 + 6000
        Thread.Sleep(600)
        Dim previous As BitmapSource = Grab(hwnd, rightToLeft)
        While Environment.TickCount64 < deadline
            Thread.Sleep(400)
            Dim current As BitmapSource = Grab(hwnd, rightToLeft)
            If SamePixels(previous, current) Then Return current
            previous = current
        End While
        Return previous
    End Function

    ''' <summary>The kit list's placeholder while its rows load, in the manifest's two languages.</summary>
    Friend Shared ReadOnly LoadingPlaceholders As String() = {"Загрузка..", "جارٍ التحميل.."}

    ''' <summary>
    ''' A settled picture of a window whose lists have their rows. A static placeholder settles at once, so a window
    ''' that still shows it is waited for (at most <see cref="LandingTimeoutMs"/>) and grabbed again (FMSWIN-0572:
    ''' exchange-accounts was captured while the stopped server's account store was still being read). Nothing when
    ''' the placeholder never goes: such a picture is not the state its label names.
    ''' </summary>
    Friend Shared Function GrabLoaded(hwnd As IntPtr, rightToLeft As Boolean) As BitmapSource
        Dim bmp As BitmapSource = GrabSettled(hwnd, rightToLeft)
        If Not ShowsLoadingPlaceholder(hwnd) Then Return bmp
        Dim deadline As Long = Environment.TickCount64 + LandingTimeoutMs
        While ShowsLoadingPlaceholder(hwnd)
            If Environment.TickCount64 >= deadline Then Return Nothing
            Thread.Sleep(250)
        End While
        Return GrabSettled(hwnd, rightToLeft)
    End Function

    Private Shared Function ShowsLoadingPlaceholder(hwnd As IntPtr) As Boolean
        Dim names As System.Windows.Automation.Condition() = LoadingPlaceholders.
            Select(Function(text) DirectCast(New PropertyCondition(AutomationElement.NameProperty, text), System.Windows.Automation.Condition)).ToArray()
        Dim onScreen As New AndCondition(New OrCondition(names),
                                         New PropertyCondition(AutomationElement.IsOffscreenProperty, False))
        Try
            Return AutomationElement.FromHandle(hwnd).FindFirst(TreeScope.Descendants, onScreen) IsNot Nothing
        Catch ex As ElementNotAvailableException
            Return False
        End Try
    End Function

    ''' <summary>True when both pictures have the same size, format and bytes.</summary>
    Friend Shared Function SamePixels(a As BitmapSource, b As BitmapSource) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return False
        If a.PixelWidth <> b.PixelWidth OrElse a.PixelHeight <> b.PixelHeight OrElse a.Format <> b.Format Then Return False
        Dim stride As Integer = (a.PixelWidth * a.Format.BitsPerPixel + 7) \ 8
        Dim bytesA(stride * a.PixelHeight - 1) As Byte
        Dim bytesB(stride * b.PixelHeight - 1) As Byte
        a.CopyPixels(bytesA, stride, 0)
        b.CopyPixels(bytesB, stride, 0)
        Return Enumerable.SequenceEqual(bytesA, bytesB)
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
    Friend Shared Function ConfigureDisposableProfile(language As String, theme As String,
                                                      Optional chrome As ViewerChromeMode = ViewerChromeMode.Unchanged,
                                                      Optional resetManagerContext As Boolean = False) As String
        Dim storedTheme As String = Nothing
        Dim invalid As String = ValidateScene(language, theme, storedTheme)
        If invalid IsNot Nothing Then Return invalid
        ' Defence in depth: whatever the caller checked, this function never writes outside a disposable account.
        If DisposableProfileName().Length = 0 Then Return "the settings hive is written only in a disposable capture profile"
        Return WriteSceneValues(SettingsApp, SettingsSection, language, storedTheme, chrome, resetManagerContext)
    End Function

    ' ---- The owner's own account (owner decision of 2026-12-02) ----------------------------------------------------------
    ' In the owner's account a capture saves the scene values and its optional viewer chrome keys before writing
    ' them. OwnProfileBackupPath holds those values until they are restored, so the next run can repair an interruption.

    Friend Const OwnProfileVariable As String = "FMS_UI_CAPTURE_OWN_PROFILE"
    Private Const AbsentValue As String = "<absent>"

    Friend Enum ViewerChromeMode
        Unchanged
        Pinned
        Compact
    End Enum

    Private Shared ReadOnly ProfileValueNames As String() =
        {"UiLanguage", "Is_Russian_Language", "UiTheme", "WelcomeDone", "Welcome_ManagerDone"}
    Private Shared ReadOnly ViewerChromeValueNames As String() = {
        "ChromePinned", "ChromeOpacityPercent", "RecipientsOverlayOpacity", "TableOpened", "ImageFolder", "LastCounter", "LastPlayedFile", "RecentMediaFiles", "RecentFolders",
        "AppTop", "AppLeft", "AppHeight", "AppWidth", "AppDpi", "AppWindowState", "AppSuperFullScreen"}
    Private Shared ReadOnly CompactViewerChromeValues As KeyValuePair(Of String, String)() = {
        New KeyValuePair(Of String, String)("ChromeSize", "small"),
        New KeyValuePair(Of String, String)("ChromeScalePercent", "75"),
        New KeyValuePair(Of String, String)("NoRequestBeforeFileOperation", "0"),
        New KeyValuePair(Of String, String)("FilesShowTree", "1"),
        New KeyValuePair(Of String, String)("FileManagerShowLocalPlaces", "1")}
    Private Shared ReadOnly ManagerContextKeyNames As String() = {
        "Share_ManagerSettingsContext", "Share_ExchangeSettingsContext", "Share_RemoteExchangeSettingsContext",
        "Share_ScheduledSettingsContext", "Share_ScheduledJournalContext"}
    Private Shared ReadOnly ManagerBoundsKeyNames As String() = {
        "Share_Window", "Share_ExchangeSettingsBounds", "Share_ScheduledWindowBounds", "Share_ScheduledJournalBounds"}
    Private Const EmptyManagerContextJson As String = "{""SchemaVersion"":2,""LastPageId"":"""",""Pages"":{},""NavSections"":{}}"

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

    ''' <summary>Writes the scene and requested viewer chrome / manager context settings, then reads language and theme back.</summary>
    Friend Shared Function WriteSceneValues(app As String, section As String, language As String, storedTheme As String,
                                            Optional chrome As ViewerChromeMode = ViewerChromeMode.Unchanged,
                                            Optional resetManagerContext As Boolean = False) As String
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiLanguage", language)
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Is_Russian_Language", If(language = "ru", "1", "0"))
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "UiTheme", storedTheme)
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "WelcomeDone", "1")
        Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "Welcome_ManagerDone", "1")
        If chrome <> ViewerChromeMode.Unchanged Then
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ChromePinned", "1")
            ' PrintWindow omits the layered ink window, and a restored Settings window covers the toolbar.
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "ChromeOpacityPercent", "100")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "RecipientsOverlayOpacity", "100")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "TableOpened", "0")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "AppWindowState", "Normal")
            Microsoft.VisualBasic.Interaction.SaveSetting(app, section, "AppSuperFullScreen", "0")
        End If
        If chrome = ViewerChromeMode.Compact Then
            ' At the owner's saved toolbar scale a narrow monitor can put the launch button in overflow.
            For Each setting As KeyValuePair(Of String, String) In CompactViewerChromeValues
                Microsoft.VisualBasic.Interaction.SaveSetting(app, section, setting.Key, setting.Value)
            Next
        End If
        If resetManagerContext Then
            ' Keep a non-empty schema-2 shell context so SeedContextOnce does not copy legacy Sftp/Settings context
            ' while every InitiallyOpen group opens in its default expanded state.
            For Each name As String In ManagerContextKeyNames
                Microsoft.VisualBasic.Interaction.SaveSetting(app, section, name, EmptyManagerContextJson)
            Next
        End If
        Dim readLanguage As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiLanguage", "")
        Dim readTheme As String = Microsoft.VisualBasic.Interaction.GetSetting(app, section, "UiTheme", "")
        If Not String.Equals(readLanguage, language, StringComparison.Ordinal) OrElse
           Not String.Equals(readTheme, storedTheme, StringComparison.Ordinal) Then
            Return "the capture profile did not keep the configured language and theme"
        End If
        Return Nothing
    End Function

    ''' <summary>Captures scene and requested viewer chrome / manager context settings with <c>&lt;absent&gt;</c> for missing values.</summary>
    Friend Shared Function SnapshotValues(app As String, section As String,
                                          Optional chrome As ViewerChromeMode = ViewerChromeMode.Unchanged,
                                          Optional resetManagerContext As Boolean = False) As Dictionary(Of String, String)
        Dim values As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each name As String In ProfileValueNames
            values(name) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, name, AbsentValue)
        Next
        If chrome <> ViewerChromeMode.Unchanged Then
            For Each name As String In ViewerChromeValueNames
                values(name) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, name, AbsentValue)
            Next
        End If
        If chrome = ViewerChromeMode.Compact Then
            For Each setting As KeyValuePair(Of String, String) In CompactViewerChromeValues
                values(setting.Key) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, setting.Key, AbsentValue)
            Next
        End If
        If resetManagerContext Then
            For Each name As String In ManagerContextKeyNames
                values(name) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, name, AbsentValue)
            Next
            For Each name As String In ManagerBoundsKeyNames
                values(name) = Microsoft.VisualBasic.Interaction.GetSetting(app, section, name, AbsentValue)
            Next
        End If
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
    ''' Own-account configuration: repairs a backup an earlier run left behind, saves the capture values (in memory and in
    ''' <see cref="OwnProfileBackupPath"/>), writes the scene's and reads language and theme back. Nothing is written
    ''' without <c>FMS_UI_CAPTURE_OWN_PROFILE=1</c>. <paramref name="snapshot"/> is what <see cref="RestoreOwnProfile"/> puts back.
    ''' </summary>
    Friend Shared Function ConfigureOwnProfile(language As String, theme As String, ByRef snapshot As Dictionary(Of String, String),
                                               Optional chrome As ViewerChromeMode = ViewerChromeMode.Unchanged,
                                               Optional resetManagerContext As Boolean = False) As String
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
        snapshot = SnapshotValues(SettingsApp, SettingsSection, chrome, resetManagerContext)
        SaveSnapshot(OwnProfileBackupPath(), snapshot)
        Return WriteSceneValues(SettingsApp, SettingsSection, language, storedTheme, chrome, resetManagerContext)
    End Function

    ''' <summary>Puts the saved values back and removes the backup file. Nothing when no snapshot was taken.</summary>
    Friend Shared Sub RestoreOwnProfile(snapshot As Dictionary(Of String, String))
        If snapshot Is Nothing Then Return
        RestoreValues(SettingsApp, SettingsSection, snapshot)
        For Each pair As KeyValuePair(Of String, String) In snapshot
            Dim actual As String = Microsoft.VisualBasic.Interaction.GetSetting(SettingsApp, SettingsSection, pair.Key, AbsentValue)
            If Not String.Equals(actual, pair.Value, StringComparison.Ordinal) Then
                Throw New IOException($"Capture profile restoration did not restore {pair.Key}; recovery snapshot retained.")
            End If
        Next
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
    ''' Luminance sampled for theme attestation: <c>editor</c> keeps a dark <c>PhotoSurround</c> (#202020) in both
    ''' themes, so its top chrome strip (top 15%) is measured instead of the whole window.
    ''' </summary>
    Friend Shared Function ThemeLuminance(source As BitmapSource, windowId As String) As Double
        If source Is Nothing Then Return 0.0
        If String.Equals(windowId, "editor", StringComparison.Ordinal) AndAlso source.PixelHeight > 0 AndAlso source.PixelWidth > 0 Then
            Dim stripHeight As Integer = ClientBodyTopHeight(source.PixelHeight)
            Dim strip As New CroppedBitmap(source, New Int32Rect(0, 0, source.PixelWidth, stripHeight))
            Return MeanLuminance(strip)
        End If
        Return MeanLuminance(source)
    End Function

    Private Shared Function ClientBodyTopHeight(height As Integer) As Integer
        Return Math.Max(1, CInt(Math.Floor(height * 0.15)))
    End Function

    Friend Const FlatBodyThreshold As Double = 0.99
    Friend Const FlatChannelTolerance As Integer = 4
    Friend Const SoftwareRenderingHint As String =
        "retry with software rendering (HKCU\SOFTWARE\Microsoft\Avalon.Graphics DisableHWAcceleration=1 or -DisableHwAcceleration)"

    ''' <summary>
    ''' Fraction (0 to 1) of sampled pixels in the inset client body (below the top 15% title-bar strip and 2%
    ''' side/bottom edges) that fall within <see cref="FlatChannelTolerance"/> per RGB channel of the dominant colour.
    ''' </summary>
    Friend Shared Function ClientBodyDominantFraction(source As BitmapSource) As Double
        If source Is Nothing OrElse source.PixelWidth <= 0 OrElse source.PixelHeight <= 0 Then Return 1.0
        Dim converted As New FormatConvertedBitmap(source, PixelFormats.Bgra32, Nothing, 0)
        Dim w As Integer = converted.PixelWidth
        Dim h As Integer = converted.PixelHeight
        Dim y0 As Integer = ClientBodyTopHeight(h)
        Dim insetX As Integer = Math.Min(Math.Max(2, CInt(Math.Floor(w * 0.02))), Math.Max(0, (w - 1) \ 4))
        Dim insetBottom As Integer = Math.Min(Math.Max(2, CInt(Math.Floor(h * 0.02))), Math.Max(0, (h - 1) \ 4))
        Dim x0 As Integer = insetX
        Dim x1 As Integer = w - insetX
        Dim y1 As Integer = h - insetBottom
        If x1 <= x0 OrElse y1 <= y0 Then Return 1.0

        Dim stride As Integer = w * 4
        Dim pixels(stride * h - 1) As Byte
        converted.CopyPixels(pixels, stride, 0)

        Dim sampleStep As Integer = Math.Max(1, Math.Min(4, Math.Min(x1 - x0, y1 - y0)))
        Dim candidateBucket As Integer = 0
        Dim candidateR As Integer = 0
        Dim candidateG As Integer = 0
        Dim candidateB As Integer = 0
        Dim votes As Integer = 0
        Dim total As Integer = 0
        For y As Integer = y0 To y1 - 1 Step sampleStep
            Dim rowOff As Integer = y * stride
            For x As Integer = x0 To x1 - 1 Step sampleStep
                Dim off As Integer = rowOff + (x * 4)
                Dim b As Integer = pixels(off)
                Dim g As Integer = pixels(off + 1)
                Dim r As Integer = pixels(off + 2)
                Dim bucket As Integer = ((r >> 3) << 10) Or ((g >> 3) << 5) Or (b >> 3)
                If votes = 0 Then
                    candidateBucket = bucket
                    candidateR = r
                    candidateG = g
                    candidateB = b
                    votes = 1
                ElseIf bucket = candidateBucket Then
                    votes += 1
                Else
                    votes -= 1
                End If
                total += 1
            Next
        Next
        If total = 0 Then Return 1.0

        Dim nearMatches As Integer = 0
        For y As Integer = y0 To y1 - 1 Step sampleStep
            Dim rowOff As Integer = y * stride
            For x As Integer = x0 To x1 - 1 Step sampleStep
                Dim off As Integer = rowOff + (x * 4)
                Dim b As Integer = pixels(off)
                Dim g As Integer = pixels(off + 1)
                Dim r As Integer = pixels(off + 2)
                If Math.Abs(r - candidateR) <= FlatChannelTolerance AndAlso
                   Math.Abs(g - candidateG) <= FlatChannelTolerance AndAlso
                   Math.Abs(b - candidateB) <= FlatChannelTolerance Then
                    nearMatches += 1
                End If
            Next
        Next
        Return CDbl(nearMatches) / CDbl(total)
    End Function

    Friend Shared Function ProductRenderRefusal(source As BitmapSource, windowId As String) As String
        Dim label As String = If(String.IsNullOrWhiteSpace(windowId), "window", windowId)
        Dim refusal As String = RenderCheck.Refusal(source, 0, 0)
        If refusal IsNot Nothing Then
            If String.Equals(refusal, "blank render", StringComparison.Ordinal) Then
                Return $"blank render for {label}; {SoftwareRenderingHint}"
            End If
            Return refusal
        End If

        Dim headerHeight As Integer = ClientBodyTopHeight(source.PixelHeight)
        If headerHeight >= source.PixelHeight Then
            Return $"blank client area for {label}; {SoftwareRenderingHint}"
        End If
        Dim flatness As Double = ClientBodyDominantFraction(source)
        If flatness >= FlatBodyThreshold Then
            Dim pct As String = (flatness * 100.0).ToString("0.0", CultureInfo.InvariantCulture)
            Return $"blank client area for {label} ({pct}% flat); {SoftwareRenderingHint}"
        End If
        Return Nothing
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
                                    Optional language As String = Nothing, Optional theme As String = Nothing,
                                    Optional buildNumber As String = Nothing)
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
            {"profile", If(scene.Profile = KitProfile.Touch, "touch", If(scene.Profile = KitProfile.Ordinary, "ordinary", "compact"))},
            {"pixelWidth", pixelWidth},
            {"pixelHeight", pixelHeight},
            {"tree", If(req.TreeLabel, "")},
            {"build", If(buildNumber, "")}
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

    <StructLayout(LayoutKind.Sequential)>
    Friend Structure NativePoint
        Public X As Integer
        Public Y As Integer
    End Structure

    <DllImport("user32.dll")>
    Friend Shared Function SetForegroundWindow(hwnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetForegroundWindow() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function BringWindowToTop(hwnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function AttachThreadInput(attachFrom As UInteger, attachTo As UInteger, attach As Boolean) As Boolean
    End Function

    <DllImport("kernel32.dll")>
    Friend Shared Function GetCurrentThreadId() As UInteger
    End Function

    Friend Const VkAlt As Byte = &H12
    Friend Const KeyEventUp As UInteger = 2UI
    Friend Const MouseEventMove As UInteger = 1UI
    Friend Const MouseEventLeftDown As UInteger = 2UI
    Friend Const MouseEventLeftUp As UInteger = 4UI

    <DllImport("user32.dll")>
    Friend Shared Sub keybd_event(virtualKey As Byte, scanCode As Byte, flags As UInteger, extraInfo As UIntPtr)
    End Sub

    <DllImport("user32.dll")>
    Friend Shared Sub mouse_event(flags As UInteger, dx As Integer, dy As Integer, data As UInteger, extraInfo As UIntPtr)
    End Sub

    <DllImport("user32.dll")>
    Friend Shared Function GetCursorPos(ByRef lpPoint As NativePoint) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function SetCursorPos(x As Integer, y As Integer) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetTopWindow(hwnd As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetWindow(hwnd As IntPtr, cmd As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLongPtr")>
    Private Shared Function GetWindowLongPtr64(hwnd As IntPtr, nIndex As Integer) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLong")>
    Private Shared Function GetWindowLong32(hwnd As IntPtr, nIndex As Integer) As Integer
    End Function

    Friend Shared Function HasLayoutRtl(hwnd As IntPtr) As Boolean
        If hwnd = IntPtr.Zero Then Return False
        Const GwlExStyle As Integer = -20
        Const WsExLayoutRtl As Long = &H400000L
        Dim exStyle As Long = If(IntPtr.Size = 8,
                                 GetWindowLongPtr64(hwnd, GwlExStyle).ToInt64(),
                                 CLng(GetWindowLong32(hwnd, GwlExStyle)))
        Return (exStyle And WsExLayoutRtl) <> 0L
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
