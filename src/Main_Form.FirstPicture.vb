#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Diagnostics
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' The first picture or video of a launch, on screen as early as it can be (FMSWIN-0782).
'
' WHY IT NEEDS CODE AT ALL. Windows hands out WM_PAINT only when a thread has nothing else to do, and the start of
' the viewer always has something: the open posted by ProcessArgument, the Shown event, the recipients overlay, the
' floating chrome. A picture that was decoded and in its box at 770 ms was therefore painted at 1220 ms. Two things
' change that, and neither changes what the window looks like once it has settled:
'
' 1. PaintFirstPicture asks the box to paint at the moment the first picture is in it, and PaintWholeWindow asks the
'    window to paint before the rest of Main_Form_Shown runs. Control.Update delivers WM_PAINT to that window and
'    nothing else - no input, no posted call - so nothing can reenter the code that asked.
' 2. BeginLaunchMedia starts the part that needs no window - the decode of the picture, or the creation of the LibVLC
'    engine, the look for the video's subtitle files and the loading of the display driver - on a pool thread before
'    Main_Form is even constructed. The display path takes the result over. The first use of the JSON reader, which
'    Form1_Load waits for twice, is paid there as well.
Partial Public Class Main_Form

    ''' <summary>The first picture of this window has been painted (or a later one no longer counts as the first).</summary>
    Private first_Picture_Painted As Boolean = False

    ''' <summary>A new photo has already asked for its bars, so Main_Form_Shown does not draw them a second time. Set by
    ''' Draw_Perspective.</summary>
    Private first_Photo_Bars_Asked As Boolean = False

    ''' <summary>
    ''' Paints the first picture now, ahead of its bars and of everything else that is queued. Call it when the
    ''' picture is in a visible box and its scale is decided. Does nothing for every later picture, and nothing before
    ''' the window is on screen: the last folder is restored inside Form1_Load, and Main_Form_Shown asks again.
    ''' </summary>
    Private Sub PaintFirstPicture()
        If first_Picture_Painted Then Return
        If Not is_form_shown OrElse Not Me.Visible OrElse Me.WindowState = FormWindowState.Minimized Then Return

        Dim box As PictureBox = Nothing
        If is_PictureBox1_Visible Then
            box = Picture_Box_1
        ElseIf is_PictureBox2_Visible Then
            box = Picture_Box_2
        End If
        If box Is Nothing OrElse box.Image Is Nothing Then Return

        first_Picture_Painted = True
        box.Update()
        ReportLaunchTiming("picture")
    End Sub

    ''' <summary>Paints what is still unpainted of the window and its controls. The rest of the start runs after it.</summary>
    Private Sub PaintWholeWindow()
        If Me.Visible AndAlso Me.WindowState <> FormWindowState.Minimized Then Me.Update()
    End Sub

    ' ------------------------------------------------------- work started before the window ----

    ''' <summary>How long a picture decoded at launch may wait for the open that wants it. The open itself is given up
    ''' by the probe scheduler after the same time, and a file can be rewritten meanwhile.</summary>
    Private Const launch_Decode_Life_Ms As Integer = 30000

    Private Shared launch_Decode As InFlightDecodeRegistry(Of DecodeOutcome).Lease
    Private Shared launch_Decode_Path As String = Nothing
    Private Shared launch_Decode_Started_Ms As Long
    Private Shared launch_Vlc_Engine As Task(Of LibVLCSharp.Shared.LibVLC)
    Private Shared launch_Sidecars As Task(Of List(Of SidecarFile))
    Private Shared launch_Sidecars_Path As String = Nothing

    ''' <summary>The path the command line names, read the way ProcessArgument reads it; "" when there is none.</summary>
    Private Shared Function LaunchTargetOf(commandLine As IEnumerable(Of String)) As String
        If commandLine Is Nothing Then Return ""
        Dim target As String = String.Join(" ", commandLine).Trim()
        StripNoBackFlag(target)
        If target.Length = 0 Then Return ""
        Return ExplorerLaunchArguments.RepairDriveRootQuote(target)
    End Function

    ''' <summary>
    ''' Starts what the file on the command line needs and the window does not. Called from MyApplication_Startup once
    ''' it is certain that this process shows the file itself, on the UI thread - as are the two methods that take the
    ''' work over, so the fields need no lock.
    ''' </summary>
    Friend Shared Sub BeginLaunchMedia(commandLine As IEnumerable(Of String))
        Try
            Dim target As String = LaunchTargetOf(commandLine)
            Dim work As LaunchWork = LaunchMedia.WorkFor(target)
            If work = LaunchWork.None Then Return
            Task.Run(AddressOf WarmUpSettingsReaders)
            Select Case work
                Case LaunchWork.Picture
                    ' The decoder reads this option; Form1_Load reads the same value again with the others.
                    Is_Exif_AutoRotate = GetSetting(App_name, Second_App_Name, "ExifAutoRotate", "1") = "1"
                    launch_Decode_Path = target
                    launch_Decode_Started_Ms = MonotonicClock.NowMs()
                    launch_Decode = in_Flight_Decodes.Acquire(target, DecodeGroup(target),
                                                              Function() Task.Run(Function() DecodeForDisplay(target)))
                Case LaunchWork.Video, LaunchWork.Audio
                    Dim vlc_Dir As String = OptionalRuntimeManager.GetVlcRuntimeDir()
                    If vlc_Dir.Length > 0 Then
                        launch_Vlc_Engine = Task.Run(Function() CreateVlcEngine(vlc_Dir))
                        If work = LaunchWork.Video AndAlso ModernViewerPreferences.StoredPreloadVideoDriver() Then VideoDriverWarmUp.Start()
                    End If
                    launch_Sidecars_Path = target
                    launch_Sidecars = Task.Run(Function() SidecarAssociations.Discover(target))
            End Select
        Catch ex As Exception
            ' A head start only. Without it the file opens as it always did.
            AppFileLogger.LogException("Starting the launch media early", ex)
        End Try
    End Sub

    ''' <summary>
    ''' Makes the JSON reader ready for the two types Form1_Load reads: it builds its description of a type on the
    ''' first use, and that took the UI thread about 100 ms. Reads no setting and changes none - the text is a sample,
    ''' and the description is shared by the whole process.
    ''' </summary>
    Private Shared Sub WarmUpSettingsReaders()
        Try
            ResourceRegistry.Parse("[{}]")
            Dim sample As ModernViewerPreferences = New ModernViewerPreferences().Snapshot()
        Catch ex As Exception
            AppFileLogger.LogException("Preparing the settings readers at launch", ex)
        End Try
    End Sub

    ''' <summary>
    ''' The decode started at launch, when it is the one the display path is about to need - else Nothing, and the
    ''' picture decoded at launch is let go: the first picture asked for settles what it was for.
    ''' </summary>
    Private Shared Function TakeLaunchDecode(file_Path As String) As InFlightDecodeRegistry(Of DecodeOutcome).Lease
        Dim lease As InFlightDecodeRegistry(Of DecodeOutcome).Lease = launch_Decode
        If lease Is Nothing Then Return Nothing
        launch_Decode = Nothing
        If lease.Task Is Nothing Then Return Nothing

        Dim wanted As Boolean =
            String.Equals(file_Path, launch_Decode_Path, StringComparison.OrdinalIgnoreCase) AndAlso
            Not MonotonicClock.HasElapsed(MonotonicClock.NowMs(), launch_Decode_Started_Ms, launch_Decode_Life_Ms)
        ' A decode that has already failed is no answer: the file may have been locked then and free now.
        If wanted AndAlso lease.Task.IsCompleted Then
            wanted = lease.Task.Status = TaskStatus.RanToCompletion AndAlso
                     lease.Task.Result IsNot Nothing AndAlso lease.Task.Result.Loaded IsNot Nothing
        End If
        If wanted Then Return lease

        lease.Abandon()
        Return Nothing
    End Function

    ''' <summary>The LibVLC engine of this process. No window and no UI thread needed.</summary>
    Private Shared Function CreateVlcEngine(vlc_Dir As String) As LibVLCSharp.Shared.LibVLC
        LibVLCSharp.Shared.Core.Initialize(vlc_Dir)
        Return New LibVLCSharp.Shared.LibVLC("--no-video-title-show", "--no-osd", "--quiet", "--no-mouse-events")
    End Function

    ''' <summary>The engine started at launch, or Nothing when there was none or it failed. A failure is only noted: the
    ''' caller then creates the engine itself and reports what it meets, as without a head start.</summary>
    Private Shared Async Function TakeLaunchVlcEngineAsync() As Task(Of LibVLCSharp.Shared.LibVLC)
        Dim engine As Task(Of LibVLCSharp.Shared.LibVLC) = launch_Vlc_Engine
        If engine Is Nothing Then Return Nothing
        launch_Vlc_Engine = Nothing
        Try
            Return Await engine
        Catch ex As Exception
            AppFileLogger.LogException("Creating LibVLC at launch", ex)
            Return Nothing
        End Try
    End Function

    ''' <summary>The subtitle files found beside <paramref name="file_Path"/>: the answer asked for at launch when this is
    ''' the launch file, else a new look on a pool thread. An answer that is already there lets the video start at once,
    ''' instead of behind everything the start has queued by then.</summary>
    Private Shared Function TakeLaunchSidecarsAsync(file_Path As String) As Task(Of List(Of SidecarFile))
        Dim found As Task(Of List(Of SidecarFile)) = launch_Sidecars
        launch_Sidecars = Nothing
        If found IsNot Nothing AndAlso Not found.IsFaulted AndAlso
           String.Equals(file_Path, launch_Sidecars_Path, StringComparison.OrdinalIgnoreCase) Then Return found
        Return Task.Run(Function() SidecarAssociations.Discover(file_Path))
    End Function

    ' ------------------------------------------------------------------------ measurement ----

    Private Shared launch_Timing_Reported As Integer = 0

    ''' <summary>The first words of the line; scripts/Measure-FileLaunch.ps1 reads it back.</summary>
    Friend Const Launch_Timing_Prefix As String = "Launch timing: "

    ''' <summary>
    ''' With <c>FMS_UI_TIMING=1</c>: one line per process, the time from its start to the first media on screen. Never a
    ''' path or a name. Any thread - a video's first output is reported by LibVLC.
    ''' </summary>
    Private Shared Sub ReportLaunchTiming(what As String)
        If Not UiTiming.Enabled Then Return
        If Interlocked.Exchange(launch_Timing_Reported, 1) <> 0 Then Return
        Try
            Dim elapsed_Ms As Double
            Using this_Process As Process = Process.GetCurrentProcess()
                elapsed_Ms = (DateTime.Now - this_Process.StartTime).TotalMilliseconds
            End Using
            AppFileLogger.WriteLine(Launch_Timing_Prefix & what & " | " &
                                    elapsed_Ms.ToString("0", CultureInfo.InvariantCulture) & " ms")
        Catch
            ' A measurement must never cost the person a picture.
        End Try
    End Sub

    Private Sub Vlc_Media_Player_Vout(sender As Object, e As LibVLCSharp.Shared.MediaPlayerVoutEventArgs)
        If e.Count > 0 Then ReportLaunchTiming("video")
    End Sub

End Class
#End If
