Option Strict On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public Class Main_Form

    <DllImport("shlwapi.dll", EntryPoint:="AssocQueryStringW", CharSet:=CharSet.Unicode)>
    Private Shared Function AssocQueryString(flags As UInteger, str As Integer, pszAssoc As String,
                                             pszExtra As String, pszOut As StringBuilder,
                                             ByRef pcchOut As UInteger) As Integer
    End Function

    ''' <summary>Paths already handed to the shell AUTOMATICALLY in this session (ticket 090):
    ''' a second failure of the same file is not handed over again.</summary>
    Private ReadOnly external_Player_Tried As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The executable Windows has registered for the extension, or "" when the query
    ''' cannot say (nothing registered, a Store app alias). Never throws.</summary>
    Private Shared Function RegisteredHandlerExecutable(video_File_Path As String) As String
        Try
            Dim extension As String = Path.GetExtension(video_File_Path)
            If String.IsNullOrEmpty(extension) Then Return ""
            Const ASSOCF_NOTRUNCATE As UInteger = &H20UI
            Const ASSOCSTR_EXECUTABLE As Integer = 2
            Dim buffer As New StringBuilder(1024)
            Dim capacity As UInteger = CUInt(buffer.Capacity)
            If AssocQueryString(ASSOCF_NOTRUNCATE, ASSOCSTR_EXECUTABLE, extension, Nothing, buffer, capacity) <> 0 Then Return ""
            Return buffer.ToString()
        Catch ex As Exception
            Return ""
        End Try
    End Function

    Private Function ClampVideoVolume(volume As Double) As Double
        Return Math.Max(0.0, Math.Min(1.0, volume))
    End Function

    Private Function ParseVideoVolumeSetting(value As String, fallback As Double) As Double
        Dim parsed_Value As Double

        If Double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, parsed_Value) OrElse
            Double.TryParse(value, parsed_Value) Then

            Return ClampVideoVolume(parsed_Value)
        End If

        Return ClampVideoVolume(fallback)
    End Function

    Private Sub ApplyVideoAudioStateToVlc()
        If vlc_Media_Player Is Nothing Then Return

        Try
            vlc_Media_Player.Volume = CInt(Math.Round(video_Volume_Level * 100))
#If NETFRAMEWORK Then
            vlc_Media_Player.Mute = is_Video_Muted
#Else
            vlc_Media_Player.Mute = is_Video_Muted OrElse frame_Playback_Mode
#End If
        Catch
        End Try
    End Sub

    Public Sub SetVolume(volume As Double)
        SetVideoAudioState(volume, is_Video_Muted)
    End Sub

    ''' <summary>Current default video volume as a 0..100 percent (settings UI).</summary>
    Public ReadOnly Property CurrentVideoVolumePercent As Integer
        Get
            Return CInt(Math.Round(video_Volume_Level * 100))
        End Get
    End Property

    ''' <summary>Whether video starts muted by default (settings UI).</summary>
    Public ReadOnly Property CurrentVideoMuted As Boolean
        Get
            Return is_Video_Muted
        End Get
    End Property

    Public Sub SetVideoAudioState(volume As Double, muted As Boolean)
        video_Volume_Level = ClampVideoVolume(volume)
        is_Video_Muted = muted
        ApplyVideoAudioStateToVlc()
#If Not NETFRAMEWORK Then
        MarkSettingsDirty()
#End If
    End Sub

    Public Sub HandleWebBrowserDoubleClick()
        If Me.InvokeRequired Then
            Me.Invoke(New Action(AddressOf HandleWebBrowserDoubleClick))
        Else
#If Not NETFRAMEWORK Then
            ' A double click on a video TOGGLES full screen, exactly as it does on a picture (UX-109 of
            ' 123): this used to be able to leave it only, so the same gesture entered full screen over an
            ' image and did nothing over a video. The pause the first click of the pair caused is already
            ' taken back by Vlc_Video_View_MouseDoubleClick before it calls this.
            ToggleFullScreenMode()
            SlideShowStop()
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0842: HandleWebBrowserDoubleClick: toggled to " & is_Full_Screen_Mode.ToString())
#Else
            If is_Full_Screen_Mode Then
                is_Full_Screen_Mode = False
                is_Super_Full_Screen_Mode = False
                SetViewSizes()
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0842: HandleWebBrowserDoubleClick: (WebBrowser)")
            End If
#End If
        End If
    End Sub

    Public Sub HandleVideoError(errorMessage As String)
        If Me.InvokeRequired Then
            Me.Invoke(New Action(Of String)(AddressOf HandleVideoError), errorMessage)
        Else
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0865: Video error detected: " & errorMessage)

            If errorMessage.Contains("Unsupported video type") OrElse errorMessage.Contains("invalid file path") Then
                PlayVideoWithVlcAsync(Current_File_Name)
            End If
        End If
    End Sub

#If NETFRAMEWORK Then
    ''' <summary>
    ''' What the video page may call through window.external - these three and nothing
    ''' else (audit 046, D-06). ObjectForScripting used to be the main window itself, and
    ''' COM hands script EVERY public member of it: DoKey (delete, move to a recipient
    ''' slot), ProcessArgument, SetVolume. A page that a crafted file name could get a line
    ''' of script into must not be holding the form. net48 only - the mainline has no
    ''' WebBrowser.
    ''' </summary>
    <Runtime.InteropServices.ComVisible(True)>
    Public NotInheritable Class VideoPageScriptBridge
        Private ReadOnly owner As Main_Form

        Friend Sub New(owner As Main_Form)
            Me.owner = owner
        End Sub

        Public Sub HandleVideoError(errorMessage As String)
            owner.HandleVideoError(errorMessage)
        End Sub

        Public Sub SetVideoAudioState(volume As Double, muted As Boolean)
            owner.SetVideoAudioState(volume, muted)
        End Sub

        Public Sub HandleWebBrowserDoubleClick()
            owner.HandleWebBrowserDoubleClick()
        End Sub
    End Class
#End If

    ''' <summary>Hands the file to whatever Windows plays it with. Takes the path as an
    ''' argument: it used to read Current_File_Name, which by the time a slow VLC init
    ''' gave up could be a completely different file.
    ''' <paramref name="automatic"/> is False only for the explicit menu item. The hand-over is
    ''' refused when the registered handler is one of our own exes or - for an automatic one -
    ''' when this path was already handed over (ticket 090; <see cref="ExternalPlayerPolicy"/>).</summary>
    Private Sub TryOpenVideoWithDefaultPlayer(video_File_Path As String, Optional automatic As Boolean = True)
#If Not NETFRAMEWORK Then
        ' Never for a secure container (§5.4 rule 7, §7). This hands a PATH to whatever
        ' Windows has registered, and for a container that program either cannot open it
        ' or - worse - unpacks it somewhere. The honest message replaces the fallback
        ' rather than the fallback being attempted and failing quietly.
        If IsSecureContainerExtension(NavigationRules.ExtensionKey(video_File_Path)) Then
            lbl_Status.Text = Localization.T("Защищённый файл нельзя открыть во внешнем плеере")
            Return
        End If
        If IsRemoteStreamReadyFor(video_File_Path) OrElse IsUncachedRemoteEntry(video_File_Path) Then
            AppFileLogger.WriteLine("External player hand-over refused (remote file not cached): " & ResourceDisplayName(video_File_Path))
            If automatic Then
                lbl_Status.Text = (lbl_Status.Text & " " & Localization.T("Во внешнем плеере не открыто.")).Trim()
            Else
                lbl_Status.Text = Localization.T("Удалённый файл не скачан на диск - нельзя открыть во внешнем плеере")
            End If
            Return
        End If
#End If
        Try
            If Not String.IsNullOrEmpty(video_File_Path) AndAlso File.Exists(video_File_Path) Then
                Dim verdict As ExternalPlayerPolicy.Verdict = ExternalPlayerPolicy.Decide(
                    video_File_Path, RegisteredHandlerExecutable(video_File_Path),
                    Common_Module.Viewer_Process_Names, external_Player_Tried, automatic)
                If verdict <> ExternalPlayerPolicy.Verdict.Allow Then
                    AppFileLogger.WriteLine("External player hand-over refused (" & verdict.ToString() & "): " & video_File_Path)
                    ' Appended, not replaced: the caller has just said why VLC gave up.
                    lbl_Status.Text = (lbl_Status.Text & " " & Localization.T("Во внешнем плеере не открыто.")).Trim()
                    Return
                End If
                If automatic Then external_Player_Tried.Add(video_File_Path)
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0866: Opening video with default player: " & video_File_Path)

#If NETFRAMEWORK Then
                Web_Browser.DocumentText = "<html><body style='background:" &
                                        If(Form_Color_Scheme = 0, "black", "white") &
                                        "; color:" & If(Form_Color_Scheme = 0, "white", "black") &
                                        "; text-align:center; font-family:Arial;'>" &
                                        "<h3>" & Localization.T("Видео открыто во внешнем плеере") & "</h3>" &
                                        "<p>" & Path.GetFileName(video_File_Path) & "</p>" &
                                        "<p style='font-size:12px; color:gray;'>" &
                                        Localization.T("Нажмите стрелки для перехода к следующему файлу") &
                                        "</p></body></html>"
#End If

                ' Explicit UseShellExecute: opening a document needs the shell; net48
                ' defaulted to True, .NET defaults to False. On the modern build this
                ' is the ONLY video fallback when LibVLC is unavailable.
                ' The returned Process is ours to release - we never wait on it, and each
                ' one dropped on the floor held a process handle until finalization. It can
                ' be Nothing when the shell handed the file to an already-running player.
                Dim launched As Process = Process.Start(New ProcessStartInfo(video_File_Path) With {.UseShellExecute = True})
                If launched IsNot Nothing Then launched.Dispose()

                lbl_Status.Text = Localization.TF("Видео открыто во внешнем плеере: {0}", Path.GetFileName(video_File_Path))

            End If
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0867: Error opening video with default player: " & ex.Message)
            lbl_Status.Text = Localization.TF("Ошибка запуска внешнего плеера: {0}", FailureText.Describe(ex))
        End Try
    End Sub

    ''' <summary>
    ''' The single entry point to initialisation: everyone awaits the SAME task.
    '''
    ''' Handing out a fresh task per call was a race with a long fuse - while the first
    ''' call sat in the runtime download, libVlc was still Nothing, so a flip to another
    ''' video walked straight past the guard below and built a second LibVLC and a second
    ''' MediaPlayer. The first pair was then unreachable but alive: native resources
    ''' leaked, its file stayed locked (so Delete/Move on it failed), an orphaned
    ''' VideoView sat in panel_Media for ever, and both players played.
    ''' </summary>
    Private Function EnsureVlcInitializedAsync() As Task(Of Boolean)
        If libVlc IsNot Nothing AndAlso vlc_Media_Player IsNot Nothing Then Return Task.FromResult(True)
#If Not NETFRAMEWORK Then
        If Me.IsDisposed OrElse Me.Disposing OrElse vlc_Lease.IsClosing Then Return Task.FromResult(False)
        If vlc_Init_Coordinator Is Nothing Then
            vlc_Init_Coordinator = New VlcInitCoordinator(Of LibVLCSharp.Shared.LibVLC, LibVLCSharp.Shared.MediaPlayer)(vlc_Lease)
        End If

        Return vlc_Init_Coordinator.EnsureInitializedAsync(
            isReady:=Function() libVlc IsNot Nothing AndAlso vlc_Media_Player IsNot Nothing,
            isClosing:=Function() Me.IsDisposed OrElse Me.Disposing OrElse vlc_Lease.IsClosing,
            prepareRuntimeAsync:=AddressOf PrepareVlcRuntimeOffUiThreadAsync,
            tryTakePrewarmedAsync:=AddressOf TakeLaunchVlcEngineAsync,
            createEngine:=Function() As LibVLCSharp.Shared.LibVLC
                              Dim vlcDir As String = OptionalRuntimeManager.GetVlcRuntimeDir()
                              If vlcDir.Length = 0 Then Return Nothing
                              Return CreateVlcEngine(vlcDir)
                          End Function,
            createPlayer:=Function(engine As LibVLCSharp.Shared.LibVLC) As LibVLCSharp.Shared.MediaPlayer
                              Return New LibVLCSharp.Shared.MediaPlayer(engine) With {
                                  .EnableMouseInput = False,
                                  .EnableKeyInput = False
                              }
                          End Function,
            attachOnUi:=AddressOf AttachVlcPlayerOnUi,
            disposePlayer:=Sub(player As LibVLCSharp.Shared.MediaPlayer) player.Dispose(),
            disposeEngine:=Sub(engine As LibVLCSharp.Shared.LibVLC) engine.Dispose(),
            onError:=Sub(ex As Exception)
                         Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0869: LibVLC init failed: " & ex.Message)
                         ' The only trace in Release (057.S08-7): the status line then says VLC is not installed.
                         AppFileLogger.LogException("LibVLC could not be initialised", ex)
                     End Sub)
#Else
        ' Called on the UI thread only, so this needs no lock. A failed attempt is not
        ' cached - the user may install the runtime and try again.
        '
        ' IsCompleted covers faulted and cancelled too, and Result on either of those throws -
        ' so ask about the outcome, not just about completion. A task that FAULTED (which is
        ' now what a stalled runtime download produces, see
        ' OptionalRuntimeManager.Download_Inactivity_Timeout_Ms) used to be cached and awaited
        ' by every later video for the rest of the session.
        If vlc_Init_Task Is Nothing OrElse VlcInitAttemptFailed(vlc_Init_Task) Then
            vlc_Init_Task = InitializeVlcCoreAsync()
        End If
        Return vlc_Init_Task
#End If
    End Function

#If Not NETFRAMEWORK Then
    ''' <summary>Runs the VLC runtime existence check and interactive preparation without
    ''' blocking the UI thread on disk/DLL probes during cold audio or video load.</summary>
    Private Async Function PrepareVlcRuntimeOffUiThreadAsync() As Task(Of Boolean)
        Dim hasRuntime As Boolean = Await Task.Run(Function() OptionalRuntimeManager.HasVlcRuntime()).ConfigureAwait(True)
        If Me.IsDisposed OrElse Me.Disposing OrElse vlc_Lease.IsClosing Then Return False
        If Not hasRuntime Then
            lbl_Status.Text = Localization.T("Установка поддержки VLC..")
        End If

        If Not Await OptionalRuntimeManager.EnsureVlcRuntimeInteractiveAsync(Me).ConfigureAwait(True) Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0868: LibVLC runtime unavailable")
            Return False
        End If

        Return Not (Me.IsDisposed OrElse Me.Disposing OrElse vlc_Lease.IsClosing)
    End Function

    ''' <summary>Wires the WinForms VideoView and event handlers on the UI thread once the
    ''' native LibVLC engine and MediaPlayer have been constructed on a worker thread.</summary>
    Private Sub AttachVlcPlayerOnUi(engine As LibVLCSharp.Shared.LibVLC, player As LibVLCSharp.Shared.MediaPlayer)
        Dim createdView As LibVLCSharp.WinForms.VideoView = Nothing
        Try
            AddHandler player.Playing, AddressOf Vlc_Media_Player_Playing
            ' Play() is asynchronous: a corrupt file, an unreachable URL or a refused
            ' credential is reported ONLY by this event (audit 050 D-17).
            AddHandler player.EncounteredError, AddressOf Vlc_Media_Player_EncounteredError
            AddHandler player.EndReached, AddressOf Vlc_Media_Player_EndReached
            If UiTiming.Enabled Then AddHandler player.Vout, AddressOf Vlc_Media_Player_Vout
            ' The cache level while a slow source fills it (121 UX-405). Like the others it does nothing on the
            ' libvlc thread but post to the UI thread.
            AddHandler player.Buffering, AddressOf Vlc_Media_Player_Buffering

            createdView = New LibVLCSharp.WinForms.VideoView() With {
                .MediaPlayer = player,
                .Visible = False,
                .BackColor = System.Drawing.Color.Black,
                .Location = Picture_Box_1.Location,
                .Size = Picture_Box_1.Size
            }
            AddHandler createdView.MouseDoubleClick, AddressOf Vlc_Video_View_MouseDoubleClick
            AddHandler createdView.MouseClick, AddressOf Vlc_Video_View_MouseClick
            ' Moving the mouse over the picture summons the control bar - the modern
            ' build's stand-in for the transport IE used to draw around a video.
            AddHandler createdView.MouseMove, AddressOf Vlc_Video_View_MouseMove
            AddHandler createdView.MouseDown, AddressOf Vlc_Video_View_MouseDown
            AddHandler createdView.MouseUp, AddressOf Vlc_Video_View_MouseUp

            ' Host the VLC surface inside the media panel so it shares the same
            ' (panel-relative) coordinate space as the picture boxes.
            If panel_Media IsNot Nothing Then
                panel_Media.Controls.Add(createdView)
            Else
                Me.Controls.Add(createdView)
            End If
            createdView.BringToFront()
            vlc_Video_View = createdView
            WireVlcSurfaceDragDrop()
            vlc_Media_Player = player
            libVlc = engine
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0868: LibVLC initialized")
        Catch
            Try
                If createdView IsNot Nothing Then
                    If createdView.Parent IsNot Nothing Then createdView.Parent.Controls.Remove(createdView)
                    createdView.MediaPlayer = Nothing
                    createdView.Dispose()
                End If
            Catch
            End Try
            vlc_Video_View = Nothing
            vlc_Media_Player = Nothing
            libVlc = Nothing
            Throw
        End Try
    End Sub
#Else
    ''' <summary>Has this initialisation attempt finished WITHOUT giving us a working player,
    ''' so the next video should try again rather than await the same answer? Faulted and
    ''' cancelled count: only a completed-and-True attempt is worth keeping.</summary>
    Private Shared Function VlcInitAttemptFailed(attempt As Task(Of Boolean)) As Boolean
        If Not attempt.IsCompleted Then Return False
        If attempt.IsFaulted OrElse attempt.IsCanceled Then Return True
        Return Not attempt.Result
    End Function

    ''' <summary>Async so a first-run VLC download runs with the UI thread free to
    ''' pump messages (window stays responsive, repaints, isn't "Not Responding")
    ''' instead of blocking synchronously for the whole download - see w0868 fix
    ''' notes: the old sync wrapper deadlocked outright rather than just looking slow.</summary>
    Private Async Function InitializeVlcCoreAsync() As Task(Of Boolean)
        If Not OptionalRuntimeManager.HasVlcRuntime() Then
            lbl_Status.Text = Localization.T("Установка поддержки VLC..")
        End If

        If Not Await OptionalRuntimeManager.EnsureVlcRuntimeInteractiveAsync(Me) Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0868: LibVLC runtime unavailable")
            Return False
        End If

        Try
            Dim vlcDir As String = OptionalRuntimeManager.GetVlcRuntimeDir()
            If vlcDir.Length = 0 Then Return False

            LibVLCSharp.Shared.Core.Initialize(vlcDir)
            libVlc = New LibVLCSharp.Shared.LibVLC("--no-video-title-show", "--no-osd", "--quiet", "--no-mouse-events")
            vlc_Media_Player = New LibVLCSharp.Shared.MediaPlayer(libVlc) With {
                .EnableMouseInput = False,
                .EnableKeyInput = False
            }
            AddHandler vlc_Media_Player.Playing, AddressOf Vlc_Media_Player_Playing
            ' Play() is asynchronous: a corrupt file, an unreachable URL or a refused
            ' credential is reported ONLY by this event (audit 050 D-17).
            AddHandler vlc_Media_Player.EncounteredError, AddressOf Vlc_Media_Player_EncounteredError
            vlc_Video_View = New LibVLCSharp.WinForms.VideoView() With {
                .MediaPlayer = vlc_Media_Player,
                .Visible = False,
                .BackColor = System.Drawing.Color.Black,
                .Location = Picture_Box_1.Location,
                .Size = Picture_Box_1.Size
            }
            AddHandler vlc_Video_View.MouseDoubleClick, AddressOf Vlc_Video_View_MouseDoubleClick
            AddHandler vlc_Video_View.MouseClick, AddressOf Vlc_Video_View_MouseClick
            ' Host the VLC surface inside the media panel so it shares the same
            ' (panel-relative) coordinate space as the picture boxes.
            If panel_Media IsNot Nothing Then
                panel_Media.Controls.Add(vlc_Video_View)
            Else
                Me.Controls.Add(vlc_Video_View)
            End If
            vlc_Video_View.BringToFront()
            WireVlcSurfaceDragDrop()
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0868: LibVLC initialized")
            Return True
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0869: LibVLC init failed: " & ex.Message)
            ' The only trace in Release (057.S08-7): the status line then says VLC is not installed.
            AppFileLogger.LogException("LibVLC could not be initialised", ex)
            ' Release in reverse order of construction before letting go: whatever DID get
            ' built above is a live native object, and nulling the field only makes it
            ' unreachable - it does not free libvlc. This path is retried on every flip onto
            ' a video, so a machine where init fails leaked a set per attempt.
            Try
                If vlc_Video_View IsNot Nothing Then
                    If vlc_Video_View.Parent IsNot Nothing Then vlc_Video_View.Parent.Controls.Remove(vlc_Video_View)
                    vlc_Video_View.MediaPlayer = Nothing
                    vlc_Video_View.Dispose()
                End If
            Catch
            End Try
            Try
                If vlc_Media_Player IsNot Nothing Then vlc_Media_Player.Dispose()
            Catch
            End Try
            Try
                If libVlc IsNot Nothing Then libVlc.Dispose()
            Catch
            End Try
            libVlc = Nothing
            vlc_Media_Player = Nothing
            vlc_Video_View = Nothing
            Return False
        End Try
    End Function
#End If

    ''' <summary>
    ''' Can VLC be expected to reach this media? For anything on disk (including a UNC
    ''' share, which Windows resolves) File.Exists is the honest answer. A remote MRL
    ''' has no file to stat - only VLC's access plugins can say - so asking File.Exists
    ''' would answer False and drop the request silently. Modern only: the x86 viewer
    ''' has no way to enter a URL (see Main_Form.OpenUrl.vb).
    ''' </summary>
    Private Function CanVlcReachMedia(file_Path As String) As Boolean
        If String.IsNullOrEmpty(file_Path) Then Return False
#If Not NETFRAMEWORK Then
        If IsRemoteMediaUrl(file_Path) Then Return True
        If RemoteStreamInputFor(file_Path) IsNot Nothing Then Return True
#End If
        Return File.Exists(file_Path)
    End Function

    ''' <summary>
    ''' Wraps the media for VLC. A local path becomes file:// via Uri; a remote MRL must
    ''' be passed as a STRING with FromType.FromLocation - New Uri would mangle it and
    ''' strip the very scheme that picks the access plugin.
    ''' </summary>
    Private Function CreateVlcMedia(file_Path As String) As LibVLCSharp.Shared.Media
#If Not NETFRAMEWORK Then
        ' Spec 242 rule 21: temporary encrypted animation video stream
        Dim anim_Input As LibVLCSharp.Shared.StreamMediaInput = AnimationVideoInputFor(file_Path)
        If anim_Input IsNot Nothing Then
            Dim animMedia As New LibVLCSharp.Shared.Media(libVlc, anim_Input)
            ' Loops for ever, no sound, no subtitles (E10): the video is silent, but otherwise an ordinary video.
            For Each animation_Option As String In AnimationVideoSurfaceRules.PlayerOptions
                animMedia.AddOption(animation_Option)
            Next
            Return animMedia
        End If

        ' A secure container plays from its own decrypting stream and has no path VLC could
        ' open - which is the point: no decrypted byte ever reaches the disk
        ' (026_SPECIFICATION_SECURE_CONTAINER_FD_SEC_DOTNET10.md §5.2). The input outlives
        ' this Media and is disposed with the container, by SecureReleaseCurrent.
        Dim secure_Input As LibVLCSharp.Shared.StreamMediaInput = SecureMediaInputFor(file_Path)
        If secure_Input IsNot Nothing Then
            Return New LibVLCSharp.Shared.Media(libVlc, secure_Input)
        End If

        Dim remote_Input As LibVLCSharp.Shared.StreamMediaInput = RemoteStreamInputFor(file_Path)
        If remote_Input IsNot Nothing Then
            Return New LibVLCSharp.Shared.Media(libVlc, remote_Input)
        End If

        If IsRemoteMediaUrl(file_Path) Then
            Return New LibVLCSharp.Shared.Media(libVlc, file_Path, LibVLCSharp.Shared.FromType.FromLocation)
        End If
#End If
        Return New LibVLCSharp.Shared.Media(libVlc, New Uri(file_Path))
    End Function

    Private Async Sub PlayVideoWithVlcAsync(file_Path As String)
        If Not CanVlcReachMedia(file_Path) Then Return

        ' Fire-and-forget async: nothing cancels this once it is running, so it has to
        ' notice for itself that it is no longer wanted. Initialising VLC takes a second
        ' (minutes if the runtime has to be downloaded), and the user goes on flipping.
        Dim generation As Integer = media_Generation

#If Not NETFRAMEWORK Then
        ' The shared player may still hold an animation video (spec 242): its release is chained into
        ' vlc_Pending_Stop, which is awaited below, so the real video never starts under it.
        If AnimationVideoInputFor(file_Path) Is Nothing Then
            StopAnimationVideo()
        End If
#End If
        If Not Await EnsureVlcInitializedAsync() Then
            If generation <> media_Generation Then Return
            lbl_Status.Text = OptionalRuntimeManager.GetVlcUnavailableStatusText()
#If Not NETFRAMEWORK Then
            DisposeRemoteStreamNow()
#End If
            ' By path, not by the global: the user may be on a picture by now, and the
            ' external player would have opened THAT.
            TryOpenVideoWithDefaultPlayer(file_Path)
            Return
        End If

        ' Too late: an image (or another video) is on screen. Carrying on would raise the
        ' VideoView over it, play the old file, and leave current_Loaded_File_Name naming
        ' this video - so coming back to it later would be skipped as "already loaded".
        If generation <> media_Generation Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0870: stale video play dropped: " & file_Path)
            Return
        End If

#If Not NETFRAMEWORK Then
        ' Ticket 115: a stop started on a pool thread (a flip onto an image) may still be inside
        ' this player. Play() is only legal after it has left, so wait for it - and then look
        ' again, because the user went on flipping while we waited.
        Dim pending_Stop As Task = vlc_Pending_Stop
        If pending_Stop IsNot Nothing AndAlso Not pending_Stop.IsCompleted Then
            Try : Await pending_Stop : Catch : End Try
            If generation <> media_Generation OrElse Me.IsDisposed Then Return
        End If
#End If

#If Not NETFRAMEWORK Then
        Dim sidecars As List(Of SidecarFile) = If(IsRemoteStreamReadyFor(file_Path), New List(Of SidecarFile)(), Await TakeLaunchSidecarsAsync(file_Path))
        If generation <> media_Generation OrElse Me.IsDisposed Then Return
#End If
        Try
            StopGifLoopPlayback()

            is_WebBrowser_Visible = False
#If Not NETFRAMEWORK Then
            is_PictureBox1_Visible = IsAudioNowPlaying()
            If IsAudioNowPlaying() Then
                ' The audio surface paints Picture_Box_1; the photo it held is let go, and
                ' the next prefetch goes to the hidden box 2, not under the cover
                ' (audit 050 D-04 - PaintAudioSurface also clears, for a prefetch already
                ' in flight).
                ' A prefetch that COMPLETED while VLC was still initialising had put the
                ' NEXT photo in box 1 - which the release below throws away. Its verdict
                ' goes with it: left standing, "LOADED" under the next photo's name made
                ' the Right key take box 2 - still holding the PREVIOUS photo - as the
                ' ready preload, and the user sorted a picture they never saw
                ' (057.S08-4). While the verdict stands, "LOADED" can only describe box 1
                ' here: the loaded box is the hidden one, and box 2 was on screen.
                If bgWorker_Result = "LOADED" AndAlso is_Second_PictureBox_Active Then
                    bgWorker_Result = "EMPTY"
                    current_Second_File_Name = ""
                End If
                ReleasePictureBoxMedia(1)
                is_Second_PictureBox_Active = False
            End If
#Else
            is_PictureBox1_Visible = False
#End If
            is_PictureBox2_Visible = False
            Web_Browser.Visible = False
#If Not NETFRAMEWORK Then
            Picture_Box_1.Visible = IsAudioNowPlaying()
#Else
            Picture_Box_1.Visible = False
#End If
            Picture_Box_2.Visible = False
#If NETFRAMEWORK Then
            ' Clear leftover WebBrowser content when VLC takes over. Modern never
            ' navigates the dormant WebBrowser, and even reading DocumentText
            ' would force its IE ActiveX host into existence - so net48 only.
            If Not Web_Browser.DocumentText = "" Then Web_Browser.DocumentText = ""
#End If

#If Not NETFRAMEWORK Then
            ' The VLC surface copies Picture_Box_1's geometry below, and a photo zoomed by
            ' hand left that box enlarged and off-centre: a video played as a magnified crop
            ' and the audio tag panel (bounds.Height - 118) landed off-screen. Same
            ' programmatic fit as the image path (LoadStandardImageInPictureBox), so the
            ' per-folder zoom stays what the user chose (audit 057.S08-3, ticket 091).
            If zoom_Scale <> 1 Then
                is_Zoom_Applied_By_Program = True
                Try
                    ZoomToFit()
                Finally
                    is_Zoom_Applied_By_Program = False
                End Try
            End If
#End If

            vlc_Video_View.Location = Picture_Box_1.Location
            vlc_Video_View.Size = Picture_Box_1.Size
#If Not NETFRAMEWORK Then
            vlc_Video_View.Visible = Not IsAudioNowPlaying()
            If Not IsAudioNowPlaying() Then vlc_Video_View.BringToFront()
#Else
            vlc_Video_View.Visible = True
            vlc_Video_View.BringToFront()
#End If
            ' VLC just took the top of the z-order - reassert the recipients overlay.
            KeepRecipientsOverlayOnTop()

#If Not NETFRAMEWORK Then
            ' The outgoing file's position, before Play replaces it (audit 050 D-01): a
            ' video-to-video change never passes through StopVlcPlayback.
            If is_Vlc_Playing AndAlso Not String.Equals(vlc_Playing_Path, file_Path, StringComparison.OrdinalIgnoreCase) Then
                RememberCurrentVideoPosition()
            End If
            ' A different file starts here: whatever restore the previous one was still
            ' owed must not land on this one.
            ClearPendingVideoPosition()
            ' And a different file starts at 1x with no A-B marks (119 §5.1.2, Q119-1).
            ResetPlaybackExtrasForNewMedia()
            QueueRememberedVideoPosition(file_Path)
#End If
            Dim media As LibVLCSharp.Shared.Media = CreateVlcMedia(file_Path)
#If Not NETFRAMEWORK Then
            For Each sidecar In sidecars
                If sidecar.Kind = SidecarKind.Subtitle Then
                    media.AddSlave(LibVLCSharp.Shared.MediaSlaveType.Subtitle, 0UI, New Uri(sidecar.Path))
                End If
            Next
            ' The temporary animation video (spec 242): an ordinary video to the user, with the differences that it
            ' loops for ever on its own (CreateVlcMedia gave it the option), starts playing whatever the autoplay
            ' setting says, and does not hold the slideshow back.
            Dim animation_Media As Boolean = AnimationVideoInputFor(file_Path) IsNot Nothing
            video_Started_With_Repeat = CurrentEffectiveRepeat() OrElse animation_Media
            If video_Started_With_Repeat AndAlso Not animation_Media Then media.AddOption(":input-repeat=65535")
#Else
            If Is_Video_Loop OrElse VideoEndAction() = "repeat" Then media.AddOption(":input-repeat=65535")
#End If
#If Not NETFRAMEWORK Then
            pause_New_Video_When_Ready = Not VideoShouldAutoplay() AndAlso Not animation_Media
            ' A container's media is kept and watched rather than released: LibVLC writes
            ' an embedded cover to its art cache as the input starts, and the watch is what
            ' deletes it (Main_Form.Secure.vb, audit 046 G-04). Attached before Play.
            Dim keep_Media_For_Art_Watch As Boolean = WatchSecureMediaArt(file_Path, media)
#End If
            vlc_Media_Player.Play(media)
#If Not NETFRAMEWORK Then
            If Not keep_Media_For_Art_Watch Then media.Dispose()
            If Is_slide_show_mode AndAlso Not animation_Media Then
                ' Слайдшоу отдаёт темп ролику: таймер молчит, пока видео не кончится (У-09).
                SlideShowTimer.Enabled = False
                slideshow_Waits_For_Video = True
                slideshow_Video_Fallback_Timer.Stop()
                Dim dur As Long = If(vlc_Media_Player IsNot Nothing AndAlso vlc_Media_Player.Length > 0, vlc_Media_Player.Length, 0L)
                slideshow_Video_Fallback_Timer.Interval = PlaybackRules.SlideshowVideoFallbackTimeoutMs(dur, playback_Rate)
                slideshow_Video_Fallback_Timer.Start()
            End If
#Else
            media.Dispose()
#End If
            ApplyVideoAudioStateToVlc()

            is_Vlc_Playing = True
            current_Loaded_File_Name = file_Path
            ' What VLC is playing, kept apart from current_Loaded_File_Name, which the
            ' display path clears and reuses (050 D-01), and the stamp that tells this
            ' media's events from the previous one's (D-10, D-17, D-19).
            vlc_Playing_Path = file_Path
            vlc_Play_Generation = generation
#If Not NETFRAMEWORK Then
            vlc_Play_Serial += 1
#End If
#If Not NETFRAMEWORK Then
            If IsAudioNowPlaying() Then BeginAudioPlayback()
            ' Up front, then it fades out on its own - so a new video announces that it
            ' HAS a transport, instead of leaving the user to discover it by waving the
            ' mouse about.
            ShowVideoControls()
#End If
            Dim shown_Name As String = Path.GetFileName(file_Path)
#If Not NETFRAMEWORK Then
            ' Path.GetFileName on an MRL drags the query string in and returns nothing
            ' at all for an address ending in "/".
            If IsRemoteMediaUrl(file_Path) Then shown_Name = DisplayNameForMrl(file_Path)
            ' An archive entry by its own name, never the temporary copy's (audit 052 G-17).
            Dim archive_Entry_Name As String = ArchiveDisplayName(file_Path)
            If archive_Entry_Name.Length > 0 Then shown_Name = archive_Entry_Name
            Dim resource_Entry_Name As String = ResourceDisplayName(file_Path)
            If resource_Entry_Name.Length > 0 Then shown_Name = resource_Entry_Name
#End If
#If Not NETFRAMEWORK Then
            ' "Playing" is not true yet: Play() only STARTED the open, and a slow share or an address can take
            ' seconds before the first frame (121 UX-405). Say "opening" now; the Playing event says the rest.
            vlc_Shown_Name = shown_Name
            open_Announce_Pending = True
            buffering_Last_Step = -1
            buffering_Showing = False
            lbl_Status.Text = Localization.TF("Открываю: {0}..", shown_Name)
#Else
            lbl_Status.Text = Localization.TF("Видео воспроизводится через VLC: {0}", shown_Name)
#End If
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0871: Playing via LibVLC: " & file_Path)
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0872: LibVLC play failed: " & ex.Message)
            ' No path: a stream's address can carry a password (057.S08-2, S08-7).
            AppFileLogger.LogException("LibVLC play failed", ex)
            StopVlcPlayback()
            TryOpenVideoWithDefaultPlayer(file_Path)
        End Try
    End Sub

    Private Sub StopVlcPlayback()
#If Not NETFRAMEWORK Then
        If IsLiveBroadcastActive() Then ExitLiveBroadcastDisplayState()
        RememberCurrentVideoPosition()
        If slideshow_Waits_For_Video Then
            slideshow_Waits_For_Video = False
            slideshow_Video_Fallback_Timer.Stop()
            If Is_slide_show_mode Then SlideShowTimer.Enabled = True
        End If
        ' The extras belong to the media that is going away: 1x again, no A-B marks
        ' (119 §5.0.1).
        ResetPlaybackExtrasForNewMedia()
        UpdateCursorHideTimer()
#End If
#If Not NETFRAMEWORK Then
        WaitForPendingVlcStop()
#End If
        If vlc_Media_Player IsNot Nothing AndAlso is_Vlc_Playing Then
            Try
                vlc_Media_Player.Stop()
                vlc_Media_Player.Media = Nothing
            Catch ex As Exception
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0873: LibVLC stop error: " & ex.Message)
            End Try
        End If
#If Not NETFRAMEWORK Then
        ' A live broadcast's stream input may be freed only once the player is stopped (spec 023).
        DisposeLiveVlcMedia()
        DisposeRemoteStreamNow()
#End If
        is_Vlc_Playing = False
        vlc_Playing_Path = ""
        If vlc_Video_View IsNot Nothing Then vlc_Video_View.Visible = False
#If Not NETFRAMEWORK Then
        ' No video, no transport: it must not linger over the next image.
        HideVideoControls()
        ' The track list belongs to the video that just stopped.  Explicitly run
        ' the same visibility rule here (rather than waiting for a future VLC
        ' Playing event), otherwise "Дорожки" remains in the toolbar over the
        ' image that follows it.
        ApplyVideoTracksButtonVisibility()
#End If
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>Скрыть поверхность сразу (визуально мгновенно), а блокирующий Stop
    ''' увести с UI-потока (У-10). ВАЖНО: перед файловой операцией результат обязательно
    ''' await-ить - лок должен быть снят до Move/Delete.</summary>
    Friend Function StopVlcPlaybackAsync() As Task
        If IsLiveBroadcastActive() Then ExitLiveBroadcastDisplayState()
        RememberCurrentVideoPosition()
        is_Vlc_Playing = False
        vlc_Playing_Path = ""
        If vlc_Video_View IsNot Nothing Then vlc_Video_View.Visible = False
        HideVideoControls()
        ApplyVideoTracksButtonVisibility()
        ResetPlaybackExtrasForNewMedia()
        UpdateCursorHideTimer()
        If slideshow_Waits_For_Video Then
            slideshow_Waits_For_Video = False
            slideshow_Video_Fallback_Timer.Stop()
            If Is_slide_show_mode Then SlideShowTimer.Enabled = True
        End If

        Dim remoteHandle As IDisposable = DetachRemoteStreamHandle()
        Dim player = vlc_Media_Player
        If player Is Nothing Then
            DisposeRemoteStreamAfterPendingStop(remoteHandle)
            Return Task.CompletedTask
        End If
        ' Ticket 115: the stop is native work on a pool thread. It is counted in, so the
        ' instance is not freed under it, and chained behind the previous stop, so two never
        ' run against one player. The next Play awaits it (PlayVideoWithVlcAsync).
        If Not vlc_Lease.TryEnter() Then
            DisposeRemoteStreamAfterPendingStop(remoteHandle)
            Return Task.CompletedTask
        End If
        Dim previous As Task = vlc_Pending_Stop
        Dim stopping As Task = Task.Run(Sub()
                                            Try
                                                If previous IsNot Nothing Then
                                                    Try : previous.Wait() : Catch : End Try
                                                End If
                                                player.Stop()
                                                player.Media = Nothing
                                            Catch
                                            Finally
                                                remoteHandle?.Dispose()
                                                vlc_Lease.Leave()
                                            End Try
                                        End Sub)
        vlc_Pending_Stop = stopping
        Return stopping
    End Function

    ''' <summary>Ticket 115: counts native LibVLC work in flight (a pool-thread stop, a tag
    ''' parse, a cold engine/player init) and refuses new work once the window is closing, so
    ''' the instance is never freed under a running thread.</summary>
    Private ReadOnly vlc_Lease As New VlcNativeLease()

    ''' <summary>Coordinates single-flight off-UI-thread cold LibVLC initialization.</summary>
    Private vlc_Init_Coordinator As VlcInitCoordinator(Of LibVLCSharp.Shared.LibVLC, LibVLCSharp.Shared.MediaPlayer)

    ''' <summary>The newest pool-thread stop; the next Play and the synchronous stop wait for it.</summary>
    Private vlc_Pending_Stop As Task

    ''' <summary>Synchronous callers (UI thread) must not call into the player while a pool
    ''' stop is still inside it. Bounded: a share that never lets go must not hang the window.</summary>
    Private Sub WaitForPendingVlcStop()
        Dim pending As Task = vlc_Pending_Stop
        If pending Is Nothing OrElse pending.IsCompleted Then Return
        Try : pending.Wait(3000) : Catch : End Try
    End Sub
#End If

    ''' <summary>The file VLC was last told to play, "" when stopped. Not
    ''' current_Loaded_File_Name: the display path clears that before VLC is stopped, which
    ''' is how a position was never saved on a file change (audit 050 D-01).</summary>
    Private vlc_Playing_Path As String = ""

    ''' <summary>media_Generation of the file VLC was last told to play. An event of the
    ''' player is acted on only while this is still the generation on screen: a libvlc
    ''' event is posted, and by the time it runs the user may be on another file
    ''' (045 §3 theme 2; audit 050 D-17, D-19).</summary>
    Private vlc_Play_Generation As Integer = -1

    Private Function IsVlcEventCurrent(event_Generation As Integer) As Boolean
        Return is_Vlc_Playing AndAlso event_Generation = vlc_Play_Generation AndAlso event_Generation = media_Generation
    End Function

    ''' <summary>
    ''' A failed open (audit 050 D-17). Play() is asynchronous, so a corrupt or unsupported
    ''' file, an unreachable URL or a refused credential never threw - the surface stayed
    ''' black under "playing through VLC", and the external-player fallback, which only ran
    ''' when Play threw, never ran. Now the status says so, and a local file goes to the
    ''' external player as the synchronous failure always did.
    ''' </summary>
    Private Sub Vlc_Media_Player_EncounteredError(sender As Object, e As EventArgs)
        Dim event_Generation As Integer = vlc_Play_Generation
#If Not NETFRAMEWORK Then
        ' On this thread, like the generation: non-zero while an animation video's media is in the player (spec 242).
        Dim animation_Serial As Integer = AnimationVideoEventSerial()
#End If
        Try
            If Me.IsDisposed OrElse Not Me.IsHandleCreated Then Return
            Me.BeginInvoke(Sub()
#If Not NETFRAMEWORK Then
                               ' An animation has no external player to fall back to and no status of a video's: its
                               ' surface says the route failed and the picture stays.
                               If animation_Serial <> 0 Then
                                   OnAnimationVideoError(animation_Serial)
                                   Return
                               End If
#End If
                               If Not IsVlcEventCurrent(event_Generation) Then Return
#If Not NETFRAMEWORK Then
                               If IsLiveBroadcastActive() Then
                                   NotifyLivePlayerEnded(event_Generation)
                                   Return
                               End If
#End If
                               Dim failed_Path As String = vlc_Playing_Path
                               Dim shown_Name As String = Path.GetFileName(failed_Path)
                               Dim logged_Path As String = failed_Path
#If Not NETFRAMEWORK Then
                               If IsRemoteMediaUrl(failed_Path) Then
                                   shown_Name = DisplayNameForMrl(failed_Path)
                                   ' Never an address as typed: it can carry a password or a
                                   ' token, and current.log is what "Send logs" ships (057.S08-2).
                                   logged_Path = MediaUrl.ForLog(failed_Path)
                               Else
                                   Dim archive_Failed_Name As String = ArchiveDisplayName(failed_Path)
                                   If archive_Failed_Name.Length > 0 Then shown_Name = archive_Failed_Name
                                   Dim resource_Failed_Name As String = ResourceDisplayName(failed_Path)
                                   If resource_Failed_Name.Length > 0 Then shown_Name = resource_Failed_Name
                               End If
#End If
                               AppFileLogger.WriteLine("LibVLC could not play: " & logged_Path)
                               StopVlcPlayback()
#If Not NETFRAMEWORK Then
                               ' An error level, so that in the full screen without panels - where the status line
                               ' cannot be seen - the toast says it (121 UX-404, 124).
                               Notify(Localization.TF("VLC не смог воспроизвести: {0}", shown_Name), NotifyLevel.Error)
#Else
                               lbl_Status.Text = Localization.TF("VLC не смог воспроизвести: {0}", shown_Name)
#End If
#If Not NETFRAMEWORK Then
                               If IsRemoteMediaUrl(failed_Path) Then Return
#End If
                               TryOpenVideoWithDefaultPlayer(failed_Path)
                           End Sub)
        Catch
            ' The form can go away between the check and the post - nothing to do.
        End Try
    End Sub

    Private Sub Vlc_Video_View_MouseDoubleClick(sender As Object, e As MouseEventArgs)
#If Not NETFRAMEWORK Then
        ' The first click of the pair flipped playback - WinForms raises MouseClick once,
        ' then MouseDoubleClick - and a double-click means "full screen", not "full screen,
        ' and also pause". Put it back, but ONLY when that click did flip it, on this same
        ' video (audit 050 D-15): in "click = next file" mode there was nothing to undo, and
        ' reverting from a stale flag paused the video that had just opened.
        video_Click_Next_Timer.Stop()
        If e.Button = MouseButtons.Left AndAlso last_Click_Toggled_Generation = media_Generation Then RevertClickPlayPause()
        last_Click_Toggled_Generation = -1
        ' Only the left button's pair means full screen (UX-109 of 123): the right button's double press
        ' is two menu requests, and it now TOGGLES, so it must not be allowed to flip the screen.
        If e.Button <> MouseButtons.Left Then Return
#End If
        HandleWebBrowserDoubleClick()
    End Sub

    Private Sub Vlc_Media_Player_Playing(sender As Object, e As EventArgs)
        ' This event arrives on a libvlc thread. Calling the player's own methods from
        ' inside its callback risks a deadlock in the native layer (all the more so when
        ' the UI thread is doing Stop() at that moment during a fast flip), and
        ' video_Volume_Level / is_Video_Muted are read here as well. BeginInvoke, never
        ' Invoke: waiting for the UI thread from a VLC callback is the deadlock itself.
#If Not NETFRAMEWORK Then
        ' On this thread: non-zero while an animation video's media is in the player (spec 242); the UI half tells a live
        ' session's event from a stale one's.
        Dim animation_Serial As Integer = AnimationVideoEventSerial()
#End If
        Try
            If Me.IsDisposed OrElse Not Me.IsHandleCreated Then Return
            Me.BeginInvoke(Sub()
#If Not NETFRAMEWORK Then
                               ' A stale session's event is dropped; the live animation video goes on to what every video gets.
                               If animation_Serial <> 0 AndAlso Not OnAnimationVideoPlaying(animation_Serial) Then Return
#End If
                               ApplyVideoAudioStateToVlc()
#If Not NETFRAMEWORK Then
            ' A video reopened to apply Repeat owes the user the second
            ' it was at - and this is the first moment it will seek.
            ApplyPendingVideoPosition()
            ' Track lists do not exist until VLC is actually playing -
            ' this event is the first moment they can be read. ONCE per
            ' media (audit 050 D-10): Playing is raised again on every
            ' resume from pause, and re-applying the preference then
            ' took back the user's pick of a second track in the same
            ' language. Marked only once the lists were readable.
            If tracks_Applied_Serial <> vlc_Play_Serial AndAlso ApplyPreferredTracks() Then
                tracks_Applied_Serial = vlc_Play_Serial
            End If
            ' The rate, applied ONCE per media for the same reason (119 §5.1.3):
            ' re-applying on every resume would fight a speed the user just set.
            ' A new file arrives here at 1x (explicit SetRate, never "assume");
            ' a repeat reopen arrives at the kept rate.
            If rate_Applied_Serial <> vlc_Play_Serial Then
                rate_Applied_Serial = vlc_Play_Serial
                ApplyPlaybackRate(playback_Rate, announce:=False)
            End If
            ApplyVideoTracksButtonVisibility()
            Dim started_Paused As Boolean = pause_New_Video_When_Ready
            If pause_New_Video_When_Ready Then
                pause_New_Video_When_Ready = False
                vlc_Media_Player.Pause()
                ShowVideoControls()
            End If
            ' The first Playing of a media says what is happening now (121 UX-405, UX-416): playing, or - with
            ' autoplay off - ready and paused; and a different sentence for audio. Not on a resume, not on a reopen.
            If open_Announce_Pending Then
                open_Announce_Pending = False
                AnnouncePlaybackStarted(started_Paused)
            End If
            ' 119 Ф-6: a video over full screen joins the hiding modes.
            UpdateCursorHideTimer()
            If slideshow_Waits_For_Video AndAlso vlc_Media_Player IsNot Nothing AndAlso vlc_Media_Player.Length > 0 Then
                slideshow_Video_Fallback_Timer.Stop()
                slideshow_Video_Fallback_Timer.Interval = PlaybackRules.SlideshowVideoFallbackTimeoutMs(vlc_Media_Player.Length, playback_Rate)
                slideshow_Video_Fallback_Timer.Start()
            End If
#End If
                           End Sub)
        Catch
            ' The form can go away between the check and the post - nothing to do.
        End Try
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>Which Play() the preferred tracks were applied for (audit 050 D-10).</summary>
    Private vlc_Play_Serial As Integer = 0
    Private tracks_Applied_Serial As Integer = -1

    ' --- opening and buffering (121 UX-405) ---------------------------------------------------

    ''' <summary>The name the status line uses for the media that was just opened.</summary>
    Private vlc_Shown_Name As String = ""

    ''' <summary>A new media was opened and its first Playing has not said so yet.</summary>
    Private open_Announce_Pending As Boolean

    ''' <summary>The last buffering step written to the status line (-1 = none), and whether the line shows one now.</summary>
    Private buffering_Last_Step As Integer = -1
    Private buffering_Showing As Boolean

    ''' <summary>What the status line says once a media plays: for a video the sentence it always had, for audio its own
    ''' ("Воспроизводится"), and for a media opened paused (autoplay off) that it is ready and waiting. A muted start says
    ''' so (UX-416): the program can start silent by a remembered default, and nothing on the bar used to show it.</summary>
    Private Sub AnnouncePlaybackStarted(startedPaused As Boolean)
        If IsLiveBroadcastActive() Then Return
        Dim sentence As String
        If startedPaused Then
            sentence = Localization.TF("Готово, на паузе: {0}", vlc_Shown_Name)
        ElseIf IsAudioNowPlaying() Then
            sentence = Localization.TF("Воспроизводится: {0}", vlc_Shown_Name)
        Else
            sentence = Localization.TF("Видео воспроизводится через VLC: {0}", vlc_Shown_Name)
        End If
        If is_Video_Muted Then sentence &= " - " & Localization.T("Звук выключен")
        buffering_Showing = False
        lbl_Status.Text = sentence
    End Sub

    ''' <summary>libvlc raised the cache level (0..100) on one of its own threads: post it to the UI thread, the same
    ''' way the Playing event does, and only for the media on screen.</summary>
    Private Sub Vlc_Media_Player_Buffering(sender As Object, e As LibVLCSharp.Shared.MediaPlayerBufferingEventArgs)
        Dim event_Generation As Integer = vlc_Play_Generation
        Dim cache As Single = e.Cache
        Try
            If Me.IsDisposed OrElse Not Me.IsHandleCreated Then Return
            Me.BeginInvoke(Sub()
                               If Not IsVlcEventCurrent(event_Generation) OrElse IsLiveBroadcastActive() Then Return
                               Dim shown As Integer = TransportRules.NextBufferingStep(cache, buffering_Last_Step)
                               If shown < 0 Then Return
                               If shown >= 100 Then
                                   ' Full again: go back to the ordinary sentence - but only if the line still shows ours.
                                   buffering_Last_Step = -1
                                   If buffering_Showing Then AnnouncePlaybackStarted(Not IsVlcActuallyPlaying())
                                   Return
                               End If
                               buffering_Last_Step = shown
                               buffering_Showing = True
                               lbl_Status.Text = Localization.TF("Буферизация: {0} %", shown.ToString(Globalization.CultureInfo.InvariantCulture))
                           End Sub)
        Catch
            ' The form can go away between the check and the post - nothing to do.
        End Try
    End Sub

    ''' <summary>media_Generation of the last left click that flipped playback, -1 when the
    ''' last click did not (audit 050 D-15).</summary>
    Private last_Click_Toggled_Generation As Integer = -1

    ''' <summary>"Click = next file" waits out the double-click time first, so the first
    ''' click of a double-click (full screen) never navigates (audit 050 D-15).</summary>
    Private WithEvents video_Click_Next_Timer As New Timer()
    Private video_Click_Next_Generation As Integer = -1

    ''' <summary>Whether the slideshow is paused waiting for a video to reach EndReached (У-09).</summary>
    Private slideshow_Waits_For_Video As Boolean = False
    Private WithEvents slideshow_Video_Fallback_Timer As New Timer()

    Private Sub Slideshow_Video_Fallback_Timer_Tick(sender As Object, e As EventArgs) Handles slideshow_Video_Fallback_Timer.Tick
        slideshow_Video_Fallback_Timer.Stop()
        AdvanceSlideshowAfterVideo()
    End Sub

    ''' <summary>Advances the slideshow after a video finishes, or on fallback timeout.</summary>
    Private Function AdvanceSlideshowAfterVideo() As Boolean
        slideshow_Video_Fallback_Timer.Stop()
        If Not slideshow_Waits_For_Video Then Return False
        slideshow_Waits_For_Video = False
        If Not Is_slide_show_mode Then Return False
        SlideShowTimer.Enabled = True
        ReadShowMediaFile(Mode_InSlideShow)
        Return True
    End Function

    ''' <summary>
    ''' Called by the display path as the screen moves to another file, BEFORE it clears
    ''' current_Loaded_File_Name: the playing file's position is stored now, because VLC
    ''' is stopped only later, by which time nothing names the file any more - so "remember
    ''' position" never saved anything on a file change (audit 050 D-01). A stream from
    ''' "Open URL" ends here too (D-05).
    ''' </summary>
    Friend Sub NoteLeavingCurrentMedia()
        If is_Vlc_Playing Then RememberCurrentVideoPosition()
        If IsLiveBroadcastActive() Then ExitLiveBroadcastDisplayState()
        is_Stream_On_Screen = False
    End Sub

    Private Sub video_Click_Next_Timer_Tick(sender As Object, e As EventArgs) Handles video_Click_Next_Timer.Tick
        video_Click_Next_Timer.Stop()
        If video_Click_Next_Generation = media_Generation AndAlso is_Vlc_Playing Then ReadShowMediaFile(Mode_Next)
    End Sub

    Private Sub Vlc_Media_Player_EndReached(sender As Object, e As EventArgs)
        ' Captured HERE, on the libvlc thread (reading an Integer is safe): the callback
        ' below runs later, and by then the user may have pressed Next and be on a new file
        ' that this end must not skip (audit 050 D-19).
        Dim event_Generation As Integer = vlc_Play_Generation
        Try
            If Me.IsDisposed OrElse Not Me.IsHandleCreated Then Return
            Me.BeginInvoke(Sub()
                               If Not IsVlcEventCurrent(event_Generation) Then Return
                               If IsLiveBroadcastActive() Then
                                   NotifyLivePlayerEnded(event_Generation)
                                   Return
                               End If
                               ' The animation video loops for ever on its own: it has no end to remember, to advance from or to
                               ' restart in a tight loop (spec 242).
                               If IsAnimationVideoMedia() Then Return
                               ' The defensive A-B path (119 Ф-4, decision Q119-2): inside an
                               ' armed span reaching the end is never "end" - the watcher
                               ' always wins because B cannot be set in the last 500 ms, and
                               ' this catches a stalled UI thread or a lost tick. The video
                               ' reopens at A without being marked finished and without
                               ' advancing the slideshow.
                               If ab_Loop.Phase = AbPhase.Armed Then
                                   ReopenAtAbStart()
                                   Return
                               End If
                               ' Repeat was switched on while this media played (121 UX-413): it was not started with the
                               ' native loop, so the end of the pass is where it goes round - one reopen at the start,
                               ' now WITH the loop, instead of a restart at the moment the user flipped the switch.
                               If TransportRules.RepeatAtEnd(CurrentEffectiveRepeat(), video_Started_With_Repeat, IsLiveBroadcastActive()) Then
                                   RestartCurrentVideoPreservingPosition(0.0F)
                                   Return
                               End If
                               ' Watched to the end: it opens from the start next time, and an
                               ' older mid-file resume point goes (audit 050 D-11).
                               RememberVideoFinished(vlc_Playing_Path)
                               If AdvanceSlideshowAfterVideo() Then Return
                               If If(IsAudioNowPlaying(), AudioEndAction() <> "next", VideoEndAction() <> "nextFile") Then Return
                               audio_Auto_Advancing = True
                               Try
                                   ReadShowMediaFile(Mode_Next)
                               Finally
                                   audio_Auto_Advancing = False
                               End Try
                           End Sub)
        Catch
        End Try
    End Sub
#End If

    Private Sub Vlc_Video_View_MouseClick(sender As Object, e As MouseEventArgs)
        If vlc_Media_Player Is Nothing Then Return
#If NETFRAMEWORK Then
        If e.Button = System.Windows.Forms.MouseButtons.Right Then
            Try
                If vlc_Media_Player.IsPlaying Then
                    vlc_Media_Player.Pause()
                Else
                    vlc_Media_Player.Play()
                End If
            Catch
            End Try
        End If
#Else
        ' The press on the video ends the F10 panel mode, like a press on a picture (UX-105 of 123).
        ChromeLeaveKeyboardMode()
        ' The release that ended a mouse-gesture stroke is not a click (FMSWIN-0386).
        If ConsumeGestureClick(e.Button) Then Return
        If e.Button = System.Windows.Forms.MouseButtons.Left AndAlso ConsumeSurfaceWindowDragClick() Then Return
        Select Case e.Button
            Case System.Windows.Forms.MouseButtons.Left
                ' Play/pause moved to the left button - where every video player has put
                ' it. It was on the right until now, and the right button has a menu to
                ' open (Main_Form.VideoMenu.vb). Remember which way it went: a double-click
                ' has to undo it (see Vlc_Video_View_MouseDoubleClick).
                If VideoClickMovesToNextFile() Then
                    last_Click_Toggled_Generation = -1
                    video_Click_Next_Generation = media_Generation
                    video_Click_Next_Timer.Interval = Math.Max(1, SystemInformation.DoubleClickTime)
                    video_Click_Next_Timer.Stop()
                    video_Click_Next_Timer.Start()
                Else
                    last_Click_Toggled_Generation = media_Generation
                    video_Click_Paused = TogglePlayPause()
                    RefreshVideoControlsState()
                    ShowVideoControls()
                End If
            Case System.Windows.Forms.MouseButtons.Right
                ShowVideoContextMenu(vlc_Video_View.PointToScreen(e.Location))
            End Select
#End If
    End Sub

#If NETFRAMEWORK Then
    ' net48 only: the modern build has a single video engine (LibVLC) and its
    ' dispatcher never routes here (SPECIFICATION_DOTNET10_MODERN_BUILD §6.2).
    Private Sub LoadVideoInWebBrowser(video_File_Path As String)
        Try
            StopGifLoopPlayback()
            is_WebBrowser_Visible = False
            is_PictureBox1_Visible = False
            is_PictureBox2_Visible = False

            Dim video_File_As_Uri As New Uri(video_File_Path)
            Dim video_File_Absolute_Uri As String = video_File_As_Uri.AbsoluteUri

            Dim loop_Attribute As String = If(Is_Video_Loop, " loop", "")
            Dim muted_Attribute As String = If(is_Video_Muted, " muted", "")
            Dim muted_Script_Value As String = If(is_Video_Muted, "true", "false")

            Dim text_Color As String = If(Form_Color_Scheme = 0, "white", "black")

            Dim video_Html_Content As String = "<video id='videoPlayer' controls autoplay" & loop_Attribute & muted_Attribute & " style='width:100%;height:calc(100% - " & height_For_instruments_on_WebPanel & "px);object-fit:fill;'" &
                            " onerror=""fmsReportVideoError('Error: Unsupported video type (video element error)');"">" &
                            WebVideoMarkup.SourceTag(video_File_Absolute_Uri) &
                            "<track kind='captions' default>" &
                            "<p style='color: " & text_Color & "; text-align: center;'>" &
                            Localization.T("Ваш браузер не поддерживает видео.") & "</p>" &
                            "</video>"

            Dim html As String = "<html><head><meta http-equiv='X-UA-Compatible' content='IE=edge'>" &
                     "<style>" &
                     "body { margin: 0; overflow: hidden; background: " &
                            If(Form_Color_Scheme = 0, "black", "white") & "; }" &
                     "video { width: 100%; height: calc(100% - " & height_For_instruments_on_WebPanel & "px); object-fit: fill; position: absolute; top: 0; left: 0; }" &
                     "</style>" &
                     "<script>" &
                     "var fmsErrorReported = false;" &
                     "function fmsReportVideoError(msg) {" &
                     "  if (fmsErrorReported) return;" &
                     "  fmsErrorReported = true;" &
                     "  try { window.external.HandleVideoError(msg); }" &
                     "  catch(e) {" &
                     "    try {" &
                     "      var v = document.getElementById('videoPlayer');" &
                     "      var p = document.createElement('p');" &
                     "      p.style.color='" & text_Color & "'; p.style.textAlign='center';" &
                     "      p.innerText = msg;" &
                     "      if (v && v.parentNode) v.parentNode.insertBefore(p, v.nextSibling);" &
                     "    } catch(e2) {}" &
                     "  }" &
                     "}" &
                     "function handlePageDoubleClick() { try { window.external.HandleWebBrowserDoubleClick(); } catch(e) {} }" &
                     "</script>" &
                     "</head>" &
                     "<body oncontextmenu='return false;' ondblclick='handlePageDoubleClick();'>" & video_Html_Content &
                     "<script>" &
                     "var player = document.getElementById('videoPlayer');" &
                     "player.volume = " & video_Volume_Level.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) & ";" &
                     "player.muted = " & muted_Script_Value & ";" &
                     "player.oncontextmenu = function(e) { e.preventDefault(); if (this.paused) this.play(); else this.pause(); return false; };" &
                     "player.onvolumechange = function() { try { window.external.SetVideoAudioState(this.volume, this.muted); } catch(e) { } };" &
                     "player.addEventListener('error', function() { fmsReportVideoError('Error: Unsupported video type (media error)'); });" &
                     "player.addEventListener('stalled', function() { setTimeout(fmsWatchdog, 100); });" &
                     "function fmsWatchdog() {" &
                     "  if (fmsErrorReported) return;" &
                     "  if (player.error || player.networkState === 3 || (player.readyState < 1 && player.networkState !== 2)) {" &
                     "    fmsReportVideoError('Error: Unsupported video type or no playable data. Source: ' + (player.currentSrc || 'not found'));" &
                     "  }" &
                     "}" &
                     "setTimeout(fmsWatchdog, 2500);" &
                     "</script></body></html>"

            last_Loaded_Uri = ""
            Web_Browser.DocumentText = html
            current_Loaded_File_Name = Current_File_Name

            is_WebBrowser_Visible = True
            is_PictureBox1_Visible = False
            is_PictureBox2_Visible = False

            UpdateControlVisibility()

            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0850: WebBrowser is loaded with URI: " & video_File_Absolute_Uri)
        Catch ex As Exception
            Web_Browser.DocumentText = "<html><body style='background:black; color:" &
                            If(Form_Color_Scheme = 0, "black", "white") &
                            "; text-align:center;'><p>Error preparing video player: " & WebVideoMarkup.AttributeValue(FailureText.Describe(ex)) & "</p></body></html>"
            is_WebBrowser_Visible = False

            UpdateControlVisibility()
            lbl_Status.Text = Localization.TF("Ошибка загрузки видео: {0}", FailureText.Describe(ex))
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0860: Error loading video: " & ex.Message)
        End Try
    End Sub
#End If

End Class
