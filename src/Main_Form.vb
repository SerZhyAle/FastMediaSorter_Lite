'sza130806lite
'sza240823 eto pizdec
'sza250411 random, filters, etc
'sza250502 refactor
'sza250506 grok
'FastMediaSorter
'sza2505207
'sza250606 gemini
'sza250608 copilot
'sza250609 gif fix
'sza250617 
'sza250721 choose file
'sza250723 the viewer
'sza250808 zoom_Scale 
'sza251009 is_Super_Full_Screen_Mode

Option Strict On

Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.Win32
Imports System.Diagnostics ' Add this line with other imports


' Not ComVisible: the only COM consumer was the x86 video page's window.external, which
' now gets VideoPageScriptBridge instead of the whole form (audit 046, D-06).
Public Class Main_Form

    ' Explicit constructor (same body the VB compiler used to synthesize) so the
    ' modern build can neutralize the IE WebBrowser right after InitializeComponent:
    ' an invisible control never gets a Win32 handle, so its ActiveX host is never
    ' instantiated - safe on IE-less systems (SPECIFICATION_DOTNET10_MODERN_BUILD §6.2).
    Public Sub New()
        InitializeComponent()
#If Not NETFRAMEWORK Then
        Web_Browser.Visible = False
#If DEBUG Then
        Dim debugIcon As Icon = Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        If debugIcon IsNot Nothing Then
            Me.Icon = debugIcon
            AddHandler Disposed, Sub() debugIcon.Dispose()
        End If
#End If
#End If
    End Sub

#If Not NETFRAMEWORK Then
    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            If ViewerStartCheck.IsActive Then Return True
            Return MyBase.ShowWithoutActivation
        End Get
    End Property
#End If

    ' MEDIA-VIEWER rule 5: the slideshow interval is at least 1 s, including the repeated-start
    ' halving of the running interval (the stored preference stays unchanged). It was 30 ms, which
    ' flashes pictures at about 30 Hz.
    Private Const slide_show_limit As Integer = 1000
    Private Const max_Namber_of_Recent_Folders As Integer = 100
    ' FROZEN name - one mutex for both exes (see CLAUDE.md). Friend so that
    ' Application_Events can create it at Startup, which is the only moment early
    ' enough to close the window in which two launches can both become instances.
    Friend Const app_Mutex_Name As String = "FastMediaSorterSingleInstanceMutex"
    ' Sent over WM_COPYDATA instead of a file path when a bare second launch (no
    ' arguments) finds this instance already running: "bring your window back".
    ' Colons make it impossible to collide with a real path.
    Friend Const Show_Window_Command As String = "::fms-show-window::"
#If NETFRAMEWORK Then
    Private Const max_Number_Of_Files_For_List As Integer = 100000 'after - the array without sorting (x86: a 32-bit process)
#Else
    ' Mainline: a guard against an absurd folder, not a sorting limit - past it the list is an array,
    ' still sorted (020 section 4). Above 100 000 files the limit used to hand back the file-system
    ' order while the sort box kept naming the one the user had chosen.
    Private Const max_Number_Of_Files_For_List As Integer = 2000000
#End If
    Private Const height_For_instruments_on_WebPanel As String = "45"
    ' step_size_while_color_Search and percent_of_color_deviation are the DYNAMIC BACKGROUND COLOUR's
    ' own numbers (EdgeSampler.CalculateBackgroundColor). The letterbox bars' (LETTERBOX-BARS 4, 5,
    ' 6) live once in LetterboxFillMath and are not read from here.
    Private Const percent_of_second_Color_Point = 20
    Private Const step_size_while_color_Search = 100
    Private Const SW_SHOWNOACTIVATE As Integer = 4
    Private Const SW_RESTORE As Integer = 9
    Private Const percent_of_color_deviation As Integer = 4
    Private Const first_Color_X As Integer = 0
    Private Const first_Color_Y As Integer = 0
    Private Const second_Color_X As Integer = 5
    Private Const second_Color_Y As Integer = 5
    Private Const first_run_top = 50
    Private Const first_run_left = 50
    Private Const first_run_width = 800
    Private Const first_run_height = 600
    ' No Top/Left ceilings any more: a saved position is validated against
    ' SystemInformation.VirtualScreen, i.e. the desktop the user actually has.
    Private Const main_form_position_Limit_Width = 3000
    Private Const main_form_position_Limit_Width_Low = 320
    Private Const main_form_position_Limit_Height = 3000
    Private Const main_form_position_Limit_Height_Low = 240
    Private Const the_Height_For_buttons = 20
    Private Const the_Width_For_buttons = 15
    Private Const top_first_line = 0
    Private Const left_first_column = 0
    Private Const biggest_slide_show_interval = 10000
    ' At or above this slideshow interval the background drawing (perspective bars +
    ' dynamic-colour analysis) is allowed; below it the flips come too fast to be worth
    ' the GDI+ pixel work, so it is forced off. Owner rule: works at 5 s and slower.
    ' Both are LETTERBOX-BARS host conditions (section 2), kept once in LetterboxFillMath: the
    ' 5000 ms slideshow floor (the dynamic-colour analysis follows the same owner rule) and the
    ' 50 ms redraw throttle.
    Private Const slideshow_limit_to_change_color As Integer = LetterboxFillMath.FastSlideshowIntervalMs
    Private Const how_long_wait_before_draw_perspective As Integer = LetterboxFillMath.RedrawThrottleMs
    Private Const max_Number_Of_Recent_Media_Files As Integer = 50

#If NETFRAMEWORK Then
    ' x86/net48: no AVIF/HEIC/JXL decoder exists on its target OSes (Win 7/8.1 WIC has
    ' no HEIF or JPEG XL codec), so those stay in web_specific_image_extensions - scanned
    ' and sortable with an honest "unsupported" status, never claimed as displayable.
    Public Image_File_Extensions As String() = {".jpg", ".gif", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".ico", ".wmf", ".emf", ".exif", ".webp"}
    Private web_specific_image_extensions As New HashSet(Of String) From {".heic", ".heif", ".avif", ".jxl", ".svg"}
#Else
    ' Modern: AVIF/HEIC/HEIF and JPEG XL (spec 236) decode via Magick.NET behind the
    ' IImageDecoder seam (epic O-3), so they are first-class displayable formats here.
    ' Both builds scan the same file set - the x86 exe keeps them in the web-specific list.
    Public Image_File_Extensions As String() = {".jpg", ".gif", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".ico", ".wmf", ".emf", ".exif", ".webp", ".avif", ".heic", ".heif", ".jxl"}
    Private web_specific_image_extensions As New HashSet(Of String) From {".svg"}
#End If
    Private video_File_Extensions As New HashSet(Of String) From {".webm", ".ogg", ".3g2", ".mkv", ".3gp", ".mp4", ".m4v", ".m4a", ".mov", ".mp3", ".avi", ".wmv", ".asf", ".mpg", ".mpeg", ".flv", ".wav", ".wma"}

#If Not NETFRAMEWORK Then
    ' Track the kind of media currently displayed (audio/video/image)
    ' for routing to the correct surface and controlling visibility/behavior
    Private current_Media_Display_Kind As MediaKind = MediaKind.Image
#End If

    Public Current_Folder_Path As String = ""
    Public Is_slide_show_mode As Boolean = False
    Public Is_to_show_picture_sizes As Boolean = False
    Public Is_to_show_file_sizes As Boolean = True
    Public Is_to_show_file_datetime As Boolean = True

    Private recent_Media_File_List As New List(Of String)
#If NETFRAMEWORK Then
    Private Image_Panel_Form As Image_Panel_Form
#End If
    Private toolTip As ToolTip
    Private zoom_Scale As Single = 1.0F

    ''' <summary>True when the media surface is at Fit - no free zoom: left clicks
    ''' navigate, drag pans, and (modern) the perspective bars may show. Legacy reads
    ''' its zoom_Scale arithmetic; the modern build reads the viewport state (spec 012
    ''' §4.1, where the zoom_Scale = 0 flag no longer exists).</summary>
    Private Function MediaIsAtFit() As Boolean
#If Not NETFRAMEWORK Then
        Return Not zoom_Mode_Free
#Else
        Return zoom_Scale = 1.0F
#End If
    End Function


    ' Add these missing variable declarations near the top of the class:
    'Private Current_File_Name As String = ""
    'Private Current_Image_Path As String = ""
    'Private App_name As String = "FastMediaSorter"
    'Private Second_App_Name As String = "Settings"
    'Private Form_Color_Scheme As Integer = 1
    'Private Is_Russian_Language As Boolean = False
    'Private Is_No_Background_Tasks As Boolean = False
    'Private Is_Copying_not_Moving As Boolean = False
    'Private Is_no_request_before_file_operation As Boolean = False
    'Private Is_Pespective As Boolean = True
    'Private Picture_Box_Width_At_Panel As Integer = 80
    'Private Picture_Box_Height_At_Panel As Integer = 80
    'Private Hardkeys_to_move_mediafile(10) As String
    'Private Choosen_Picture_From_Panel As String = ""
#If NETFRAMEWORK Then
    Private Table_Form As Table_Form
#End If

    ' Remove this line (line 84):
    ' Private pending_Single_Click_Timer As New System.Windows.Forms.Timer()

    Private pending_Single_Click_Event As MouseEventArgs = Nothing
    Private WithEvents pending_Single_Click_Timer As New System.Windows.Forms.Timer()
    Private is_Programmatic_Resize As Boolean = False

    ' Add this timer tick handler:
    Private Sub Pending_Single_Click_Timer_Tick(sender As Object, e As EventArgs) Handles pending_Single_Click_Timer.Tick
        pending_Single_Click_Timer.Stop()

#If Not NETFRAMEWORK Then
        ' The left button is held as a gesture stroke: whether this press was a click is decided at the release
        ' (a stroke ends the pending click, a plain release lets it run), so wait for it.
        If gesture_Recognizer.IsTracking OrElse IsSurfaceWindowDragArmed() Then
            pending_Single_Click_Timer.Start()
            Return
        End If
#End If

        If pending_Single_Click_Event IsNot Nothing Then
            ' Execute the delayed single-click action
            Dim delayed_Event As MouseEventArgs = pending_Single_Click_Event
            pending_Single_Click_Event = Nothing

            ' Only call MouseUse if not in zoom mode or not left button
            If MediaIsAtFit() OrElse delayed_Event.Button <> MouseButtons.Left Then
                MouseUse(delayed_Event)
            End If

            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1149: Delayed single-click executed")
        End If
    End Sub

    Private is_form_shown As Boolean = False
    ' Monotonic milliseconds (MonotonicClock) of the last perspective draw - never wall
    ' clock, which stalls the throttle for an hour after a DST fall-back (audit B-10).
    Private last_Perspective_Draw_Ms As Long = -how_long_wait_before_draw_perspective
    ''' <summary>Held for the process lifetime; created in MyApplication_Startup.</summary>
    Friend Shared Single_Instance_Mutex As Sza.ActivationKit.SingleInstanceLock
    Private app_Run_Count As Integer
    Private media_View_Count As Integer
    Private is_Combo_Set_Auto As Boolean = False

    Private bgWorker_Pending_Args As PrefetchRequest = Nothing
    Private bgWorker_Has_Pending_Operation As Boolean = False

    Private is_File_Reseived_From_Outside As Boolean = False
    Private is_First_Scroll_Event As Boolean = False

    Private is_Second_PictureBox_Active As Boolean = False
    Private is_this_First_Picture_File_We_Show As Boolean = True
    Private is_First_Picture_Box_Need_To_Be_Cached As Boolean = False
    Private current_File_List As ReadOnlyCollection(Of String)
    Private current_File_Index As Integer
    Private current_Second_File_Name As String
    Private total_File_Count As Integer

    Private next_File_After_Current As String
    Private current_Loaded_File_Name As String
    Private history_File_Name As String
    Private current_Image_Scale As String = ""
    Private last_Back_Color As System.Drawing.Color

    Private history_Operation_Target_Path As String
    Private is_Image_Mode As Boolean = True

    Private files_List As List(Of String) = Nothing
    Private files_Array As String() = Nothing
    Private is_Files_Array_Active As Boolean = False
    Private is_Explicit_File_List_Active As Boolean = False
    ''' <summary>The folder the list in memory was read from - the honest answer to "is
    ''' the list loaded?", which used to be guessed from current_File_Index = 0.</summary>
    Private folder_List_Loaded_For As String = ""
    ''' <summary>Bumped every time files_List/files_Array is REPLACED (a scan, an empty
    ''' folder, a one-file list from Explorer) - never by an in-place edit. A file operation
    ''' remembers it, and its completion, rollback or undo touches the list only while it
    ''' still matches (audit 047, C-13; FileOpRules.ListStampMatches).</summary>
    Private file_List_Generation As Integer = 0

    Private is_Dragging As Boolean = False
    Private last_Drag_Update_Time As DateTime = DateTime.MinValue
    Private Const DRAG_UPDATE_INTERVAL_MS As Integer = 16
    ''' <summary>Where inside the box the pan grabbed it, in panel_Media coordinates.
    ''' Replaces the old "box position at drag start + delta" pair: the delta was
    ''' measured in the moving box's own client coordinates, which made the picture
    ''' follow the hand at half speed.</summary>
    Private drag_Grab_Offset As Size

    Private is_Table_Form_Open As Boolean
    ' Monotonic milliseconds (MonotonicClock) of the last accepted navigation - never wall
    ' time: a DateTime.Now stamp refused every flip and every slideshow tick for up to an
    ' hour after the DST fall-back (audit 048, A-08). Far in the past = nothing yet (half of
    ' Long.MinValue, so "now - last" cannot overflow).
    Private last_Action_Ms As Long = Long.MinValue \ 2
    Private is_Full_Screen_Mode As Boolean
    Private is_Super_Full_Screen_Mode As Boolean
    Private is_External_Input_Received As Boolean = False
    Private was_External_Input_Previously As Boolean
    Private WithEvents SlideShowTimer As New System.Windows.Forms.Timer()
    Private is_Slide_Show_Random_Mode As Boolean
    ' One generator for the whole random feature. VB's Rnd() without a Randomize() call
    ' starts from the same seed in every process: the "random" slideshow replayed the
    ' same files in the same order every session (and the first file came from a second,
    ' time-seeded generator - two different sources for one feature).
    Private ReadOnly slideshow_Rng As New Random()
    Private is_WebBrowser_Visible As Boolean
    Private is_PictureBox1_Visible As Boolean
    Private is_PictureBox2_Visible As Boolean
    Private last_Loaded_Uri As String = ""
    Private is_Folder_Read_Required As Boolean = False
    Private total_Files_Count_Text As String = "0"
    Private mouse_Down_Start_Point As Point

    Private video_Volume_Level As Double = 1
    Private is_Video_Muted As Boolean = False
    Private is_TextBox_Editing As Boolean = False

    ' LibVLC fallback player (for formats the IE WebBrowser cannot decode: ZMBV/AVI, VP9, etc.)
    Private libVlc As LibVLCSharp.Shared.LibVLC = Nothing
    Private vlc_Video_View As LibVLCSharp.WinForms.VideoView = Nothing
    Private vlc_Media_Player As LibVLCSharp.Shared.MediaPlayer = Nothing
    ''' <summary>The one initialisation, shared by every caller (see EnsureVlcInitializedAsync).</summary>
    Private vlc_Init_Task As System.Threading.Tasks.Task(Of Boolean) = Nothing
    Private is_Vlc_Playing As Boolean = False
#If Not NETFRAMEWORK Then
    ''' <summary>Set before Play for the optional "open paused" behaviour; consumed
    ''' on VLC's Playing callback, where pausing is safe.</summary>
    Private pause_New_Video_When_Ready As Boolean
#End If

    ''' <summary>Bumped for every new media shown. Work started asynchronously in one
    ''' generation must fold quietly if the generation has moved on by the time it
    ''' resumes - nothing cancels it, so it has to check.</summary>
    Private media_Generation As Integer = 0

    ''' <summary>Identity of the latest "open this path" request (argument, resume, unlock
    ''' retry) - moved by a request being ACCEPTED and by navigation, never by media being
    ''' displayed, which is what media_Generation counts (ticket 106).</summary>
    Private ReadOnly open_Requests As New OpenRequestSequence()

#If NETFRAMEWORK Then
    ' The one-operation-deep history of the x86 viewer. On the mainline these three are
    ' replaced by undo_Entries (Main_Form.FileOperations.vb) - a bounded stack that also
    ' covers deletions and renames - and are fenced away rather than left to rot as two
    ' histories that can disagree (017_SPECIFICATION_RECYCLE_BIN_AND_UNDO_DOTNET10.md §3.5).
    Dim history_Source_File_Name As String = ""
    Dim history_Destination_File_Name As String = ""
    ' What the recorded operation actually WAS. Undo used to branch on the current
    ' Is_Copying_not_Moving instead: flip the mode to "copy" after moving a file and U
    ' deleted it at the destination - the only copy left - instead of moving it back.
    Private history_Was_Copy As Boolean
#End If
    Private WithEvents BgWorker As New BackgroundWorker()
    Private is_BgWorker_Online As Boolean

    ''' <summary>Signalled when the worker's DoWork actually leaves.
    '''
    ''' Why not BackgroundWorker.IsBusy: it is cleared by a completion callback posted
    ''' to the UI thread - and FormClosing IS the UI thread, spinning in Thread.Sleep
    ''' with no message pump. The callback could never arrive, so both waits burned
    ''' their whole timeout (1 s + 5 s) every time and then freed VLC, the picture boxes
    ''' and the streams under a worker that was still running.</summary>
    Private ReadOnly bgworker_Done As New ManualResetEventSlim(True)
    Private ReadOnly fileop_Done As New ManualResetEventSlim(True)

    Private bgWorker_Result As String = "EMPTY"
    Private pictureBox1_Stream As IO.MemoryStream
    Private pictureBox2_Stream As IO.MemoryStream
    Private Const WmCopyData As Integer = &H4A

    Private all_Supported_Extensions As New HashSet(Of String)()
    Private recent_Folder_List As New List(Of String)

#If Not NETFRAMEWORK Then
    ''' <summary>Additive .NET 10 preferences from the expanded Settings contract.</summary>
    Private modern_Preferences As ModernViewerPreferences
#End If

    Private WithEvents FileOperationWorker As New BackgroundWorker
    ' The operation currently handed to FileOperationWorker. Written and read on the UI
    ' thread only (the worker gets its own copy through e.Argument), so its completion
    ' handler always knows what it was - even on the error path, where e.Result throws.
    Private current_File_Op As FileOp

    Private WithEvents ResizeDebounceTimer As New System.Windows.Forms.Timer()
    Private is_Last_Full_Screen_State As Boolean = False
    ' The window state full screen was entered from, restored on leaving it (audit B-17).
    Private pre_Full_Screen_Window_State As FormWindowState = FormWindowState.Normal

    Private WithEvents gif_Restart_Timer As New System.Windows.Forms.Timer()
    Private gif_Total_Duration_Ms As Integer = 0
    Private gif_Restart_Image_Ref As Image = Nothing
    ' LETTERBOX-BARS 0.3 section 2: standalone frame-0 snapshot of the playing GIF so a resize
    ' or trailing perspective redraw never samples a later animation frame or disturbs playback.
    Private gif_First_Frame_Snapshot As Bitmap = Nothing




    Private last_Media_Area_Click_Time As DateTime = DateTime.MinValue
    Private last_Media_Area_Click_Button As MouseButtons = MouseButtons.None
    Private ReadOnly DoubleClickTimeThreshold As Integer = SystemInformation.DoubleClickTime


    Private Const WM_COPYDATA As Integer = &H4A




    Private Const minimum_time_before_next_media_file_Ms As Long = 40





#If NETFRAMEWORK Then
    ' Add this handler in Main_Form
    Private Sub Image_Panel_Form_FormClosed(sender As Object, e As FormClosedEventArgs)
        Dim chosen As String = Choosen_Picture_From_Panel
        Choosen_Picture_From_Panel = "" ' Optionally reset after use
        ApplyTriageHandOff(chosen)
    End Sub
#End If

#If Not NETFRAMEWORK Then
    ''' <summary>A ViewerHandoff of the file manager: a local path or a place of a configured resource (slice 23-N).</summary>
    Private Sub ApplyManagerHandOff(choice As ManagerActivationResult)
        If choice Is Nothing Then Return
        If choice.IsRemote Then
            Dim descriptor As ResourceDescriptor = Nothing
            If choice.Location IsNot Nothing AndAlso choice.Location.Place IsNot Nothing Then
                Dim resId As String = choice.Location.Place.ResourceId
                descriptor = ResourceRegistry.Load().FirstOrDefault(Function(r) String.Equals(r.Id, resId, StringComparison.OrdinalIgnoreCase))
            End If
            If descriptor IsNot Nothing Then
                ConnectAndEnterResource(descriptor, choice.DirectoryPath, selectRemotePath:=choice.FullPath)
            Else
                Notify(Localization.T("Ресурс удалён"), NotifyLevel.Warning)
            End If
        ElseIf Not String.IsNullOrEmpty(choice.LocalPath) Then
            ProcessArgument(choice.LocalPath)
        End If
    End Sub
#End If

    ''' <summary>The picture chosen in the triage list of the panel (slice 23-N).</summary>
    Private Sub ApplyTriageHandOff(triagePath As String)
        If String.IsNullOrEmpty(triagePath) Then Return
#If Not NETFRAMEWORK Then
        Dim listedIndex As Integer = IndexOfFileInListIgnoreCase(triagePath)
        If listedIndex >= 0 Then
            If Not TextEditorAllowsLeaving(Sub() ApplyTriageHandOff(triagePath)) Then Return
            SlideShowStop()
            current_File_Index = listedIndex
            ReadShowMediaFile(Mode_SetFile, bypass_Throttle:=True)
            Return
        End If
        ' Never forward an orphaned remote/archive cache copy to External_message: ApplyArgument
        ' would leave the open session and try to open the cache folder as a local path.
        If RemoteCachePaths.IsSessionCopy(triagePath) Then Return
#End If
        External_message(triagePath)
    End Sub

#If Not NETFRAMEWORK Then
    Private Function IndexOfFileInListIgnoreCase(file_Path As String) As Integer
        If is_Files_Array_Active Then
            If files_Array Is Nothing Then Return -1
            Return Array.FindIndex(files_Array, Function(item) String.Equals(item, file_Path, StringComparison.OrdinalIgnoreCase))
        End If
        If files_List Is Nothing Then Return -1
        Return files_List.FindIndex(Function(item) String.Equals(item, file_Path, StringComparison.OrdinalIgnoreCase))
    End Function
#End If


    ' Removed with the long-run stability sweep: a WM_USER+1 receiver that mapped a shared
    ' section handed to it in WParam and then called CloseHandle on it. Nothing in the
    ' package has ever sent that message - cross-instance forwarding is WM_COPYDATA, in
    ' Application_Events.vb - so it was a live handle-closing path driven entirely by
    ' whatever else might post WM_USER+1 to our window.
    Protected Overrides Sub WndProc(ByRef m As Message)

#If Not NETFRAMEWORK Then
        ' The borderless main window (188 §6): the caption is claimed as client area, the outer
        ' resize bands are re-classified and the minimum tracking size fits the window-controls
        ' panel. Full handling keeps the single-instance and media-key routing below untouched.
        If ChromeWindowBorderWndProc(m) Then Return

        ' Hardware media keys may arrive as an application command rather than KeyDown.
        ' The normal key route honours the current binding and the media applicability gate.
        If m.Msg = &H319 AndAlso PlaybackRules.IsMediaPlayPauseCommand(m.LParam.ToInt64()) Then
            Dim press As New KeyEventArgs(Keys.MediaPlayPause)
            last_KeyDown_Code = Keys.MediaPlayPause
            last_KeyDown_Was_Repeat = False
            KeybUse(press, GetWas_slideshow())
            If press.Handled Then
                m.Result = New IntPtr(1)
                Return
            End If
        End If

        ' APP-COMMANDS (L0315): a command request carries its own tag; the file forward below is untouched.
        If m.Msg = WM_COPYDATA AndAlso HandleAppCommandCopyData(m) Then Return
#End If

        If m.Msg = WM_COPYDATA Then

            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0888: WM_COPYDATA")
            Try
                Dim cds As COPYDATASTRUCT = CType(Marshal.PtrToStructure(m.LParam, GetType(COPYDATASTRUCT)), COPYDATASTRUCT)
                ' Only a forward from one of our own launches opens anything. WM_COPYDATA
                ' authenticates nothing; untagged, any process that could reach this window
                ' made it open a path of its choosing (053 F-06/F-07).
                If Not SingleInstanceProtocol.IsViewerCopyData(cds.dwData) Then
                    AppFileLogger.WriteLine("WM_COPYDATA without the viewer tag - ignored")
                    MyBase.WndProc(m)
                    Return
                End If
                ' The sender (Application_Events) encodes the path as UTF-8. Decode it safely
                ' with payload bounds validation to prevent large allocations on UI thread (057.S15-6).
                Dim received_Data As String = ""
                If Not SingleInstanceProtocol.TryDecodePayload(cds.cbData, cds.lpData, received_Data) Then
                    AppFileLogger.WriteLine("WM_COPYDATA from a viewer launch carried invalid or excessive data")
                    Return
                End If

                ' Answer at once and act after: the sender counts a delivery only on this
                ' value (a helper window answering 0 no longer passes for us), and it waits
                ' at most 3 s - opening a file on a sleeping share inside this call would
                ' read as "not delivered" and the file would open twice.
                m.Result = New IntPtr(SingleInstanceProtocol.Handled_Result)
                Dim forwarded As String = received_Data
                BeginInvoke(New Action(
                    Sub()
                        Try
                            External_message(forwarded)
                        Catch ex As Exception
                            AppFileLogger.LogException("Opening a forwarded argument", ex)
                        End Try
                    End Sub))
            Catch ex As Exception
                AppFileLogger.LogException("Processing a forwarded WM_COPYDATA", ex)
            End Try
            Return
        End If

        MyBase.WndProc(m)
    End Sub








    Private Sub Button1_Click(sender As Object, e As EventArgs) Handles btn_Select_Folder.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0305: btn_Select_Folder")
        SelectFolderViaDialog()
    End Sub

    ''' <summary>Asks for a folder and opens it. Shared by the toolbar button and the
    ''' folder box's right-click menu (Main_Form.FolderMenu.vb) - one behaviour, one
    ''' place.</summary>
    Friend Sub SelectFolderViaDialog()
        Using folder_Browser_Dialog As New FolderBrowserDialog()
            folder_Browser_Dialog.SelectedPath = Current_Folder_Path

            folder_Browser_Dialog.Description = Localization.T("Выберите папку с медиафайлами..")
#If Not NETFRAMEWORK Then
            ' The Vista-style dialog .NET uses shows Description only as the title.
            folder_Browser_Dialog.UseDescriptionForTitle = True
#End If

            ' Explicit owner: a native dialog cannot carry TopMost, and what keeps it
            ' above a viewer pinned "поверх всех окон" is being owned by it.
            If folder_Browser_Dialog.ShowDialog(Me) = System.Windows.Forms.DialogResult.OK Then
#If Not NETFRAMEWORK Then
                ' Picking a folder is a change of context, so the archive - and its
                ' temporary directory - goes now rather than at shutdown (§4.3).
                LeaveArchive()
                LeaveResource()
#End If
                Current_Folder_Path = folder_Browser_Dialog.SelectedPath
                lbl_Status.Text = Localization.TF("выбрана папка: {0}", Current_Folder_Path)
                Is_No_Background_Tasks = False
                ReadShowMediaFile(Mode_FolderAndFile)
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w0310: Folder read")
            End If
        End Using
    End Sub











    Private Sub Form1_DragEnter(sender As Object, e As DragEventArgs) Handles Me.DragEnter
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.Copy
        Else
            e.Effect = DragDropEffects.None
        End If
    End Sub

    Private Sub Form1_DragDrop(sender As Object, e As DragEventArgs) Handles Me.DragDrop
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            Dim files() As String = CType(e.Data.GetData(DataFormats.FileDrop), String())
            For Each file As String In files
                ProcessArgument(file)
                Exit For
            Next
#If Not NETFRAMEWORK Then
            ' Several files dropped: the first opens and the rest are not queued - say so, instead of nothing
            ' (124 UX-212). After the open, so its own status line does not cover this one.
            If files IsNot Nothing AndAlso files.Length > 1 Then
                Dim dropped As Integer = files.Length
                BeginInvoke(New MethodInvoker(Sub() Notify(Localization.TF("Открыт первый из {0} файлов - остальные не открыты.", dropped), NotifyLevel.Info)))
            End If
#End If
        End If
    End Sub

#If NETFRAMEWORK Then
    Private Sub btn_RecentFiles_Click(sender As Object, e As EventArgs) Handles btn_RecentFiles.Click
        If recent_Media_File_List Is Nothing OrElse
            recent_Media_File_List.Count = 0 Then

            '   ViewerBox.Show(Localization.T("Нет недавних файлов."), "Recent Files", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        Dim menu As New ContextMenuStrip()
        For Each file In recent_Media_File_List.AsEnumerable().Reverse()
            Dim item = menu.Items.Add(System.IO.Path.GetFileName(file))
            item.Tag = file
        Next

        AddHandler menu.ItemClicked, Sub(s, args)
                                         Dim selectedFile = TryCast(args.ClickedItem.Tag, String)
                                         If Not String.IsNullOrEmpty(selectedFile) Then
                                             ProcessArgument(selectedFile)
                                         End If
                                     End Sub

        AddHandler menu.Closed, Sub(s, args)
                                    Dim m = DirectCast(s, ContextMenuStrip)
                                    Me.BeginInvoke(New Action(Sub() m.Dispose()))
                                End Sub

        menu.Show(btn_RecentFiles, New Point(0, btn_RecentFiles.Height))
    End Sub
#End If


    Private Sub Button2_Click(sender As Object, e As EventArgs) Handles btn_Prev_File.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1130: btn_Prev_File")
        SlideShowStop()
        ReadShowMediaFile(Mode_Prev)
    End Sub

    Private Sub Button3_Click(sender As Object, e As EventArgs) Handles btn_Next_File.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1140: btn_Next_File")
        SlideShowStop()
        ReadShowMediaFile(Mode_Next)
    End Sub











    Private Sub FirstRun_Click(sender As Object, e As EventArgs) Handles lbl_Help_Info.Click
#If Not NETFRAMEWORK Then
        If ConsumeSurfaceWindowDragClick() Then Return
#End If
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1820: lbl_Help_Info clicked and hidden")
        lbl_Help_Info.Visible = False
        lbl_Help_Info.Hide()
    End Sub

    Private Sub lbl_Info_LinkClicked(sender As Object, e As System.Windows.Forms.LinkLabelLinkClickedEventArgs) Handles lbl_Info.LinkClicked
        ' The "i" of the first panel used to open a mailto: to the author - the user's
        ' registered mail client (Outlook, whenever it was set) springing open on an
        ' information button. It is the "about file" button now: the details of the file
        ' on screen. The author stays reachable where he always was - the project link of
        ' the settings window's About page.
        ShowFileDetailsDialog()
    End Sub


    Private Sub ButI_Click(sender As Object, e As EventArgs) Handles btn_Review.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1850: btn_Review clicked")
        FolderSelected()
    End Sub

    Private Sub FolderSelected()
        Is_No_Background_Tasks = False
#If Not NETFRAMEWORK Then
        ' Re-reading a remote folder means asking the server again; the listing held by the session is a
        ' snapshot taken when it was opened.
        If IsResourceMode() Then
            RefreshActiveResource()
            Return
        End If
#End If
        If Current_Folder_Path <> "" Then
            ReadShowMediaFile(Mode_FolderAndFile)
        Else
#If Not NETFRAMEWORK Then
            ' News, not a question: the status line says it (124 UX-206/UX-207 - a modal box is for a question).
            Notify(Localization.T("Сначала откройте файл (F4) или папку с медиафайлами"), NotifyLevel.Warning)
#Else
            MsgBox(Localization.T("Сначала укажите каталог с медиафайлами.. Программа хороша, но не телепат."))
#End If
        End If
    End Sub


    ' TextBox1_KeyPress lived here: no Handles clause and no AddHandler, so it never ran
    ' (audit 048, A-20). Enter in the folder box is handled by KeybUse.




    Private Sub Form1_ResizeEnd(sender As Object, e As EventArgs) Handles Me.ResizeEnd
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1930: Form_ResizeEnd")
        ResizeDebounceTimer.Stop()
        ISizeChanged()
    End Sub


    Private Sub Button5_Click(sender As Object, e As EventArgs) Handles btn_Move_Table.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1960: btn_MoveTable")
        SlideShowStop()
#If Not NETFRAMEWORK Then
        OpenSettings(Nothing)
#Else

        ' Check if Table_Form is disposed and recreate it if necessary
        EnsureSettingsWindow()

        Table_Form.PrepareForDisplay()
        ' Without this the settings window opens BEHIND a viewer pinned "поверх всех
        ' окон": being owned by it is not enough to leave the normal z-order band
        ' (Main_Form.WindowPinning.vb).
        PinToViewerBand(Table_Form)
        ' Show() on an already-visible form throws ("Form that is already visible
        ' cannot be displayed as a modal dialog box.") and, unhandled, kills the app -
        ' so a second click on "Настройки" while the window is open just re-surfaces it.
        If Table_Form.Visible Then
            If Table_Form.WindowState = FormWindowState.Minimized Then Table_Form.WindowState = FormWindowState.Normal
            Table_Form.Activate()
        Else
            Table_Form.Show(Me)
        End If
#End If
    End Sub

    ' lbl_Folder.MouseClick used to also run CopyFilePathToClipboard() here, which
    ' fired after Label1_Click and overwrote the clipboard with the FILE path - so a
    ' click on "Каталог:" copied the file, contradicting the "copy the folder path"
    ' tooltip. The file-path copy now lives on lbl_Current_File only; the folder label
    ' keeps only Label1_Click (folder path).
    '
    ' A click on lbl_Status copies the status line itself: it can be a long error
    ' message the user needs verbatim (support), and the label may clip what does not
    ' fit - lbl_Status.Text still carries the whole string. The guard keeps a second
    ' click (double-click) from copying the confirmation message instead.

    Private Sub StatusL_MouseClick(sender As Object, e As MouseEventArgs) Handles lbl_Status.MouseClick
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1980: lbl_Status MouseClick")
        Dim copied_Message As String = Localization.T("Текст статуса скопирован в буфер")
        If lbl_Status.Text = copied_Message Then Return
        CopyTextToClipboard(lbl_Status.Text, lbl_Status, copied_Message)
    End Sub





    Private Sub ChkTopMost_CheckedChanged(sender As Object, e As EventArgs) Handles chkbox_Top_Most.CheckedChanged
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2010: chkTopMost_CheckedChanged")
        ' Moves the open settings / thumbnail window into the same band too, otherwise
        ' switching this on hides it behind the viewer. While the settings window holds
        ' the viewer down the change waits for it to close (Main_Form.WindowPinning.vb).
        ApplyAlwaysOnTop()
    End Sub


    Private Sub Label3_MouseClick(sender As Object, e As MouseEventArgs) Handles lbl_Current_File.MouseClick
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2110: lbl_Current_File.MouseClick")
        CopyFilePathToClipboard()
    End Sub

    Private Sub TextBox1_SelectedIndexChanged(sender As Object, e As EventArgs) Handles cmbox_Media_Folder.SelectedIndexChanged
        If Not is_TextBox_Editing Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2130: cmbox_MediaFolder SelectedIndexChanged")

            If cmbox_Media_Folder.SelectedIndex >= 0 Then
                Dim selected_Folder As String = cmbox_Media_Folder.SelectedItem.ToString()
#If Not NETFRAMEWORK Then
                ' Picking a recent folder leaves the archive, with its temporary directory
                ' (§4.3) - and it has to happen before Current_Folder_Path is overwritten,
                ' which is what the archive mode is recognised by.
                LeaveArchive()
                LeaveResource()
                If TryOpenAsResourceLocator(selected_Folder) Then Return
#End If
                Is_No_Background_Tasks = False
                Current_Folder_Path = selected_Folder

                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2140: currentFolderPath = " & Current_Folder_Path)
                ReadShowMediaFile(Mode_FolderAndFile)
            End If

            btn_Next_File.Focus()
        End If
    End Sub

    Private Sub SortComboBox_SelectedIndexChanged(sender As Object, e As EventArgs) Handles cmbox_Sort.SelectedIndexChanged
        If Not is_TextBox_Editing Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2150: cmbox_Sort SelectedIndexChanged")

            If Not String.IsNullOrEmpty(Current_Folder_Path) Then
                ReadShowMediaFile(Mode_FolderAndFile)
            End If
        End If
    End Sub

    Private Sub Label1_Click(sender As Object, e As EventArgs) Handles lbl_Folder.Click
        If Not String.IsNullOrEmpty(cmbox_Media_Folder.Text) Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2240: Folder sent to clipboard")
            CopyTextToClipboard(cmbox_Media_Folder.Text, lbl_Status, Localization.T("Имя папки скопировано в буфер"))
        End If
    End Sub

    Private Sub StatusL_Click(sender As Object, e As EventArgs) Handles lbl_Status.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2300: Visibility set: " & If(is_PictureBox1_Visible, "P1-YES ", "P1-NO ") & If(is_PictureBox2_Visible, "P2-YES ", "P2-NO ") & If(is_WebBrowser_Visible, "WB-YES ", "WB-NO "))
    End Sub













    ''' <summary>
    ''' Reports a caught operation failure without stopping the app.
    '''
    ''' Nine catch-alls in the navigation, file-operation and background-drawing paths used to
    ''' end in a MODAL MsgBox. In long use the causes of those catches repeat - a share that
    ''' stopped answering, a transient GDI+ error - and on a held-down navigation key the
    ''' dialogs arrived one per file, each one halting everything until it was dismissed. The
    ''' status line plus the log says the same thing and keeps the diagnostic code (E001..E105)
    ''' the user can quote, without taking the app hostage.
    ''' </summary>
    ''' <param name="context_Folder">The FOLDER the operation was about, when the caller
    ''' knows it - never a file path, because naming the folder is what tells the user which
    ''' share is down. On the mainline it turns the sentence from one about .NET into
    ''' one about the user's NAS (§3.7 of the slot-health specification): the exception is
    ''' classified and the category is what reaches the status line, while the raw message
    ''' keeps going to the log, which is what the "send the logs to the author" flow reads.
    ''' An unrecognised failure keeps the old loud wording WITH the code - an unclassified
    ''' failure must stay conspicuous (invariant 2).</param>
    Private Sub ReportOperationError(diagnostic_Code As String, ex As Exception,
                                     Optional context_Folder As String = "")
        Try
#If Not NETFRAMEWORK Then
            ' A failed operation is an ERROR, whatever prefix its sentence carries (124 UX-206): in full screen
            ' without panels it raises a toast and plays the system sound, because the status line is not on screen.
            Notify(NotifyRules.Classify(OperationErrorText(diagnostic_Code, ex, context_Folder)).Text, NotifyLevel.Error)
#Else
            lbl_Status.Text = OperationErrorText(diagnostic_Code, ex, context_Folder)
#End If
        Catch
        End Try
        AppFileLogger.LogException("Operation failed (" & diagnostic_Code & ")", ex)
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " " & diagnostic_Code & " " & If(ex Is Nothing, "", ex.Message))
    End Sub

    ''' <summary>The sentence the user sees for a caught operation failure. net48 keeps the
    ''' historical raw-exception line to the byte (invariant 10) - FailureText.Describe is
    ''' the raw text there.
    '''
    ''' On the mainline an unclassified failure keeps its diagnostic code, loud on purpose
    ''' (invariant 2 of the slot-health specification), but no longer prints the exception
    ''' (APP-BEHAVIOUR rule 6, ticket 028 Ф-3, owner decision 2026-09-24): the code goes with
    ''' a cause read from the exception's type and, when that is unknown too, with where the
    ''' log is and how to send it.</summary>
    Private Shared Function OperationErrorText(diagnostic_Code As String, ex As Exception, context_Folder As String) As String
#If NETFRAMEWORK Then
        Return Localization.TF("Ошибка операции: {0}", diagnostic_Code & " " & FailureText.Describe(ex))
#Else
        If TypeOf ex Is OperationCanceledException AndAlso FailureText.CauseOf(ex) <> FailureText.FailureCause.Network Then
            Return FailureText.Describe(ex)
        End If
        Dim engine_Failure As FileEngineOperationException = TryCast(ex, FileEngineOperationException)
        If engine_Failure IsNot Nothing Then
            Select Case engine_Failure.OutcomeKind
                Case Sza.FileEngineKit.FileEngineOutcomeKind.ContainerBusy,
                     Sza.FileEngineKit.FileEngineOutcomeKind.PartialFailure
                    Return FailureText.Describe(ex)
                Case Sza.FileEngineKit.FileEngineOutcomeKind.FileInUse
                    If engine_Failure.HolderNames IsNot Nothing AndAlso engine_Failure.HolderNames.Count > 0 Then
                        Return FailureText.Describe(ex)
                    End If
            End Select
        End If
        If Not String.IsNullOrEmpty(context_Folder) Then
            If FailureText.CauseOf(ex) = FailureText.FailureCause.DiskFull Then
                Return FailureText.Sentence(FailureText.FailureCause.DiskFull)
            End If
            Select Case PathFailure.Classify(ex)
                Case PathFailureKind.Missing
                    Return Localization.TF("! Каталог не найден: {0}", context_Folder)
                Case PathFailureKind.Denied
                    Return Localization.TF("! Нет доступа к каталогу: {0}", context_Folder)
                Case PathFailureKind.Transport
                    Return Localization.TF("! Нет связи с каталогом: {0}", context_Folder)
                Case PathFailureKind.Invalid
                    Return Localization.TF("! Недопустимый путь: {0}", context_Folder)
                ' Audit 047, C-17: both used to fall into Transport and read "no connection".
                Case PathFailureKind.Exists
                    Return Localization.TF("! Имя уже занято в каталоге: {0}", context_Folder)
                Case PathFailureKind.Locked
                    Return Localization.TF("! Файл открыт в другой программе: {0}", context_Folder)
            End Select
        End If
        Return Localization.TF("Ошибка операции: {0}", diagnostic_Code & " - " & FailureText.Describe(ex))
#End If
    End Function

    ''' <summary>The containing folder of a file path, as string work only - never
    ''' Directory.Exists, because this is called on the UI thread while handling a failure
    ''' that is very often a share which has stopped answering, and that is exactly the call
    ''' that would block there. Empty when there is no parent, which puts the caller back on
    ''' the old wording rather than on a wrong noun.</summary>
    Private Shared Function FolderOfFile(file_Path As String) As String
#If Not NETFRAMEWORK Then
        ' A server folder's file (a remote slot): its folder's address, not GetDirectoryName's
        ' backslashed rewrite of it.
        If ResourceLocator.IsLocator(file_Path) Then Return ResourceLocator.ParentOf(file_Path)
#End If
        Try
            Return If(System.IO.Path.GetDirectoryName(file_Path), "")
        Catch
            Return ""
        End Try
    End Function

    Private Sub Btn_Panel_Click(sender As Object, e As EventArgs) Handles btn_Panel.Click
        SlideShowStop()
        ShowImagePanelForm()
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>Whether the file panel window is the active one; Nothing while it is not open. The chrome counts the
    ''' viewer as active with it. A delegate, so the chrome's tick never loads the window kit by itself.</summary>
    Private file_Panel_Active As Func(Of Boolean)

    ''' <summary>
    ''' The grid lists what the viewer holds, and a file opened from outside holds a one-file list
    ''' until the first flip reads its folder (ModeReadsFolder never scans the external open itself).
    ''' A video the user watches through has no flip before the panel opens, so the grid showed that
    ''' one file alone (FMSWIN-0636). Read the folder here, exactly as the first flip does, and
    ''' consume the pending external state - without re-displaying: the file on screen, a playing
    ''' video included, is not touched.
    ''' </summary>
    Private Sub EnsureViewingListForPanel()
        If Not was_External_Input_Previously Then Return
        ' Probe for the owner's on-device check; removed when the ticket leaves that status.
        AppFileLogger.WriteLine("FMSWIN-0636 probe: the panel opens over an external one-file list, reading the folder")
        Dim is_File_Found As Boolean = True
        LoadFilesForExternalInput(is_File_Found)
    End Sub
#End If

    Private Sub ShowImagePanelForm()
#If NETFRAMEWORK Then
        If Image_Panel_Form Is Nothing OrElse Image_Panel_Form.IsDisposed Then
            Image_Panel_Form = New Image_Panel_Form()
            AddHandler Image_Panel_Form.FormClosed, AddressOf Image_Panel_Form_FormClosed
        End If
        Image_Panel_Form.PrepareForDisplay()
        PinToViewerBand(Image_Panel_Form)
        PositionChildOnViewerMonitor(Image_Panel_Form)
        Image_Panel_Form.ShowDialog(Me)
        ' A modally-closed form is NOT disposed, and this one is held in a field - so without
        ' this the last session's thumbnails (hundreds of MB on a big folder at a large card
        ' size) stayed resident behind a closed window for the rest of the viewer's run.
        ' PrepareForDisplay rebuilds everything from scratch, so there is nothing to keep.
        Image_Panel_Form.ReleaseAllCards()
#Else
        ' The kit window follows the viewer's "on top" state like every other child window.
        If SyncKitTopMost Is Nothing Then SyncKitTopMost = AddressOf KitWindows.SyncTopMost
        ' Probe for the owner's on-screen check; removed when the ticket leaves that status.
        AppFileLogger.WriteLine("FMSWIN-0484 probe: the file panel opens as the kit window")
        ' The grid snapshots the viewer's list: an externally opened file still holding its
        ' one-file list must not reach it (FMSWIN-0636).
        EnsureViewingListForPanel()
        Dim host As New FilePanelViewerHost(Me)
        Dim result As FilePanelResult = Nothing
        Try
            Dim ctx As ViewerPageContext = ViewerPageContext.ForFiles(host)
            file_Panel_Active = Function() If(KitWindows.Find(FilePanelWindow.WindowId)?.IsActive, False)
            result = TryCast(KitWindows.OpenModal(Me, FilePanelWindow.Window(ctx)), FilePanelResult)
        Finally
            file_Panel_Active = Nothing
            host.Detach()
        End Try
        If result Is Nothing Then Return
        If result.ManagerChoice IsNot Nothing Then
            ApplyManagerHandOff(result.ManagerChoice)
        Else
            ApplyTriageHandOff(result.TriagePath)
        End If
#End If
    End Sub

    Private Sub Main_Form_Deactivate(sender As Object, e As EventArgs) Handles Me.Deactivate
        ' A key released while another window had focus never sends us its key-up; the
        ' next press of it must not look like an auto-repeat (audit 047, C-20).
        last_KeyDown_Was_Repeat = False
#If Not NETFRAMEWORK Then
        ' 119 Ф-6: a hidden pointer must not carry into the window the user went to.
        RestorePlaybackCursorForInterruption()
#End If
    End Sub

    Private Sub btn_choose_file_Click(sender As Object, e As EventArgs) Handles btn_choose_file.Click
        Choose_file()
    End Sub

    Private Sub Choose_file()
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2450: btn_choose_file clicked")
        SlideShowStop()
        Using openFileDialog As New System.Windows.Forms.OpenFileDialog()
            ' Build video extensions string for filter
            Dim videoExtensions As String = String.Join(";", video_File_Extensions.Select(Function(ext) "*" & ext))
            Dim imageExtensions As String = "*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.webp;*.heic;*.heif;*.avif;*.jxl;*.svg"
            Dim archiveExtensions As String = ""
            Dim archiveFilterGroup As String = ""
#If Not NETFRAMEWORK Then
            ' A ZIP/CBZ browses like a folder (010_SPECIFICATION_ARCHIVE_BROWSING_DOTNET10.md
            ' §2.1 point 3, §12 Ф4) - only what Openable_Extensions can actually read today;
            ' 7z/RAR/CBR stay out of this dialog until Ф2 can open them for real.
            archiveExtensions = String.Join(";", ArchiveEntryFilter.Openable_Extensions.Select(Function(ext) "*" & ext))
            archiveFilterGroup = "|" & Localization.TF("Архивы|{0}", archiveExtensions)
#End If

            openFileDialog.Filter = "All Supported Files|" & imageExtensions & ";" & videoExtensions &
                               If(archiveExtensions.Length > 0, ";" & archiveExtensions, "") &
                               "|Image Files|" & imageExtensions &
                               "|Video Files|" & videoExtensions &
                               archiveFilterGroup &
                               "|JPEG Files|*.jpg;*.jpeg|PNG Files|*.png|GIF Files|*.gif|BMP Files|*.bmp|WebP Files|*.webp|HEIC Files|*.heic;*.heif|AVIF Files|*.avif|JPEG XL Files|*.jxl|SVG Files|*.svg"
            openFileDialog.InitialDirectory = If(String.IsNullOrEmpty(Current_Folder_Path), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Current_Folder_Path)
            openFileDialog.Title = Localization.T("Выберите медиафайл")
            If openFileDialog.ShowDialog(Me) = DialogResult.OK Then
                Dim selected_File_Path As String = openFileDialog.FileName
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2455: File chosen - " & selected_File_Path)

                ' ProcessArgument is the ONE ingress for a concrete file - the command line,
                ' a second instance, drag-drop, the Recent list and the editor all arrive here.
                ' The picker used to duplicate a subset of that setup and then call
                ' ReadShowMediaFile(Mode_FolderAndKnownFile) directly; in that mode
                ' UpdateFileIndexAndList deliberately does NOT rebuild the list while
                ' is_External_Input_Received is set, so the missing "files_List = {the chosen
                ' file}" line meant the display pipeline could resolve the PREVIOUS entry and
                ' the chosen file simply never opened. Delegating also brings the network
                ' probe (a dead share no longer freezes the window), the "keep what is on
                ' screen when the open fails" rule, the locked-file watch, and - on the
                ' mainline - the single archive exit, so no second archive transition is
                ' needed here.
                ProcessArgument(selected_File_Path)
            End If
        End Using
    End Sub


    Private Sub lbl_File_Number_Click(sender As Object, e As EventArgs) Handles lbl_File_Number.Click
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2460: jump to file clicked")
        SlideShowStop()
        Jump_To_file_Number()
    End Sub


    Private Sub Jump_To_file_Number()
#If Not NETFRAMEWORK Then
        ' One prompt that checks the number while it is still up (124 UX-204): a mistyped number keeps the field
        ' and says why, instead of closing on a system box titled "Error" in English. Cancel is Nothing.
        Dim typed As String = AskDialogs.Prompt(Me, AskSpecs.JumpToNumberPrompt(current_File_Index + 1, total_File_Count))
        If typed Is Nothing Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2464: jump to file cancelled")
            Return
        End If
        Dim number As Integer
        If Integer.TryParse(typed.Trim(), Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, number) AndAlso
           number > 0 AndAlso number <= total_File_Count Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2465: Jumping to file number " & number.ToString())
            JumpTo(number - 1)
        End If
        Return
#Else
        Dim fileNumber As Integer
        Dim take_number As String

        ' No XPos/YPos (audit 048, A-03): the two trailing arguments of InputBox are the
        ' dialog's POSITION, not a range. They were passed as (1, total_File_Count), so in a
        ' folder of a few thousand files the modal dialog opened below the screen and the
        ' viewer looked frozen. Without them it is centred; the range is checked below.
        take_number = InputBox(Localization.T("Введите номер файла:"), Localization.T("Перейти к файлу"), (current_File_Index + 1).ToString)

        ' Cancel / Esc gives back an empty string - that is someone changing their mind,
        ' not an error worth a modal box saying "Invalid file number".
        If String.IsNullOrEmpty(take_number) Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2464: jump to file cancelled")
            Return
        End If

        If Integer.TryParse(take_number, fileNumber) Then

            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w2465: Jumping to file number " & fileNumber.ToString())

            If fileNumber > 0 AndAlso fileNumber <= total_File_Count Then
                ' Mode_JumpTo, not the "ReadForJumpToFile" that had no branch at all -
                ' it only ever worked because the index was moved here beforehand.
                JumpTo(fileNumber - 1)
            Else
                ViewerBox.Show(Localization.T("Номер файла вне диапазона."), "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End If

        Else
            ViewerBox.Show(Localization.T("Неверный номер файла."), "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End If
#End If
    End Sub








End Class
