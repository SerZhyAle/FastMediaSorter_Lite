#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Windows.Forms
Imports System.IO
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports fmsl.Gestures

Partial Public Class Main_Form

    Private ReadOnly gesture_Recognizer As New GestureRecognizer()
    Private ReadOnly gesture_Hud As New GestureFeedbackOverlay()
    Private ReadOnly gesture_Trail As New GestureTrailOverlay()

    ''' <summary>The button whose release is about to raise a Click that belongs to a stroke (a finished or
    ''' cancelled gesture), not to a click. WinForms raises MouseClick after MouseUp wherever the pointer went,
    ''' so on the video surface the release of a stroke would otherwise open the menu or flip playback. Tied to
    ''' a BUTTON and cleared by the next press of that button, so a stroke that ends in a file change (the
    ''' click never arrives) can never swallow a later click of another button.</summary>
    Private gesture_Suppressed_Click_Button As MouseButtons = MouseButtons.None

    Friend Sub InitGestures()
        ApplyGesturePreferences()
        If panel_Media IsNot Nothing Then
            If Not panel_Media.Controls.Contains(gesture_Trail) Then panel_Media.Controls.Add(gesture_Trail)
            If Not panel_Media.Controls.Contains(gesture_Hud) Then panel_Media.Controls.Add(gesture_Hud)
            gesture_Trail.BringToFront()
            gesture_Hud.BringToFront()
        End If
    End Sub

    ''' <summary>True once for the Click that follows the release of a stroke (see
    ''' <see cref="gesture_Suppressed_Click_Button"/>); the click is then not a click.</summary>
    Friend Function ConsumeGestureClick(button As MouseButtons) As Boolean
        If gesture_Suppressed_Click_Button = MouseButtons.None OrElse gesture_Suppressed_Click_Button <> button Then Return False
        gesture_Suppressed_Click_Button = MouseButtons.None
        Return True
    End Function

    Friend Sub ApplyGesturePreferences()
        Dim prefs = GetModernPreferences()
        If prefs Is Nothing Then Return

        gesture_Recognizer.MinDistance = prefs.GesturesThreshold
        Select Case prefs.GesturesTriggerButton
            Case "Left"
                gesture_Recognizer.TriggerButton = MouseButtons.Left
            Case "Middle"
                gesture_Recognizer.TriggerButton = MouseButtons.Middle
            Case Else
                gesture_Recognizer.TriggerButton = MouseButtons.Right
        End Select
    End Sub

    Private Function GesturesActiveForContext(button As MouseButtons) As Boolean
        Dim prefs = GetModernPreferences()
        If prefs Is Nothing OrElse Not prefs.GesturesEnabled Then Return False

        ' If trigger button is Left, only allow when media fits window (no zoom pan) and no text selection
        If button = MouseButtons.Left Then
            If Not MediaIsAtFit() Then Return False
            If IsTextDocumentShown() Then Return False
        End If

        Return True
    End Function

    Friend Function TryHandleGestureMouseDown(sender As Object, e As MouseEventArgs) As Boolean
        ' A new press of a button ends whatever the last stroke of that button still claimed.
        If gesture_Suppressed_Click_Button = e.Button Then gesture_Suppressed_Click_Button = MouseButtons.None
        ' A chord (Shift/Ctrl/Alt + button) is the historical jump of the media area, never a stroke.
        If Control.ModifierKeys <> Keys.None Then Return False
        If Not GesturesActiveForContext(e.Button) Then Return False
        If e.Button <> gesture_Recognizer.TriggerButton Then Return False

        EndGestureFeedback()
        Dim pt As Point = TranslateToMediaPanel(sender, e.Location)
        gesture_Recognizer.OnMouseDown(e.Button, pt)
        Return True
    End Function

    Friend Function TryHandleGestureMouseMove(sender As Object, e As MouseEventArgs) As Boolean
        If Not gesture_Recognizer.IsTracking Then Return False

        ' The release can be lost (focus moved to another window, a dialog took the capture): moves without the
        ' button are then not a stroke, and the next release must not run an action nobody is drawing.
        If (Control.MouseButtons And gesture_Recognizer.TriggerButton) = MouseButtons.None Then
            gesture_Recognizer.Cancel()
            EndGestureFeedback()
            Return False
        End If

        Dim pt As Point = TranslateToMediaPanel(sender, e.Location)
        Dim code As String = String.Empty
        Dim hasGesture As Boolean = gesture_Recognizer.OnMouseMove(pt, code)

        Dim prefs = GetModernPreferences()
        If prefs Is Nothing Then Return hasGesture

        If prefs.GesturesShowTrail Then gesture_Trail.Extend(panel_Media, pt)

        If hasGesture Then
            ' A stroke is not a click: a click still waiting out its double-click window must not fire now.
            video_Click_Next_Timer.Stop()
            If prefs.GesturesShowHud Then
                Dim actionId = prefs.GetActionForGesture(code)
                gesture_Hud.ShowFeedback(panel_Media, code, GestureActionCatalog.GetActionTitle(actionId))
            End If
        End If

        Return hasGesture
    End Function

    Friend Function TryHandleGestureMouseUp(sender As Object, e As MouseEventArgs) As Boolean
        If Not gesture_Recognizer.IsTracking Then Return False
        ' Another button released in the middle of the stroke is not the end of it.
        If e.Button <> gesture_Recognizer.TriggerButton Then Return False

        Dim pt As Point = TranslateToMediaPanel(sender, e.Location)
        Dim finalCode As String = String.Empty
        Dim wasGesture As Boolean = gesture_Recognizer.OnMouseUp(e.Button, pt, finalCode)

        EndGestureFeedback()

        If Not wasGesture OrElse String.IsNullOrEmpty(finalCode) Then Return False

        ' The release raises a Click on a video surface that belongs to the stroke, and a left stroke leaves the
        ' pending "single click" of the picture path armed (it waits out the double-click time): both end here.
        gesture_Suppressed_Click_Button = e.Button
        pending_Single_Click_Timer.Stop()
        pending_Single_Click_Event = Nothing
        video_Click_Next_Timer.Stop()

        Dim prefs = GetModernPreferences()
        Dim actionId = If(prefs IsNot Nothing, prefs.GetActionForGesture(finalCode), "None")
        Try
            ExecuteGestureAction(actionId)
        Catch ex As Exception
            AppFileLogger.LogException("ExecuteGestureAction " & actionId, ex)
        End Try
        Return True
    End Function

    ''' <summary>Escape during a stroke cancels it. True when a stroke WAS cancelled - that press is then spent
    ''' and must not also peel a layer off the Escape ladder (zoom, slideshow, full screen).</summary>
    Friend Function CancelGesture() As Boolean
        If Not gesture_Recognizer.IsTracking Then Return False
        ' The button is still down: its release must neither run the action nor open a menu.
        gesture_Suppressed_Click_Button = gesture_Recognizer.TriggerButton
        gesture_Recognizer.Cancel()
        pending_Single_Click_Timer.Stop()
        pending_Single_Click_Event = Nothing
        EndGestureFeedback()
        Return True
    End Function

    Private Sub EndGestureFeedback()
        gesture_Hud.HideFeedback()
        gesture_Trail.Clear()
    End Sub

    Private Function TranslateToMediaPanel(sender As Object, loc As Point) As Point
        If panel_Media Is Nothing Then Return loc
        If sender Is panel_Media Then Return loc
        Dim ctrl = TryCast(sender, Control)
        If ctrl IsNot Nothing Then
            Dim screenPt = ctrl.PointToScreen(loc)
            Return panel_Media.PointToClient(screenPt)
        End If
        Return loc
    End Function

    Friend Sub ExecuteGestureAction(actionId As String)
        If String.IsNullOrWhiteSpace(actionId) OrElse actionId = "None" Then Return

        Select Case actionId
            Case "ToggleFullScreen"
                ToggleFullScreenMode()

            Case "ToggleMaximizeWindow"
                Me.WindowState = If(Me.WindowState = FormWindowState.Maximized, FormWindowState.Normal, FormWindowState.Maximized)

            Case "ZoomFit"
                RunZoomAction("zoomFit")

            Case "ZoomOriginal"
                RunZoomAction("zoomActual")

            Case "RotateClockwise"
                RotateActiveImage(clockwise:=True)

            Case "RotateCounterClockwise"
                RotateActiveImage(clockwise:=False)

            Case "FlipHorizontal"
                FlipActiveImageHorizontal()

            Case "ToggleSlideshow"
                If Is_slide_show_mode Then SlideShowStop() Else SetSlideShow(False, 0)

            Case "NextFile"
                ManualNavigationStopsShow()
                ReadShowMediaFile(Mode_Next)

            Case "PreviousFile"
                ManualNavigationStopsShow()
                ReadShowMediaFile(Mode_Prev)

            Case "FirstFile"
                ManualNavigationStopsShow()
                JumpTo(0, "первый файл")

            Case "LastFile"
                ManualNavigationStopsShow()
                JumpTo(Math.Max(0, total_File_Count - 1), "последний файл")

            Case "JumpForward10"
                ManualNavigationStopsShow()
                JumpBy(10, "+10 файлов")

            Case "JumpBackward10"
                ManualNavigationStopsShow()
                JumpBy(-10, "-10 файлов")

            Case "RandomFile"
                ManualNavigationStopsShow()
                ReadShowMediaFile(Mode_ForRandom)

            Case "TogglePlayPause"
                RunPlaybackAction("playPause")

            Case "SeekForward5s"
                GestureSeek(True, 5)

            Case "SeekBackward5s"
                GestureSeek(False, 5)

            Case "SeekForward30s"
                GestureSeek(True, 30)

            Case "SeekBackward30s"
                GestureSeek(False, 30)

            Case "VolumeUp"
                RunPlaybackAction("volumeUp")

            Case "VolumeDown"
                RunPlaybackAction("volumeDown")

            Case "ToggleMute"
                RunPlaybackAction("mute")

            Case "DeleteToRecycleBin"
                ReadShowMediaFile(Mode_Delete)

            Case "RenameFile"
                RenameCurrentFile()

            Case "OpenContainingFolder"
                ShowCurrentFileInExplorer()

            Case "OpenWithDefaultApp"
                OpenContentInDefaultProgram()

            Case "CopyFileToClipboard"
                CopyCurrentFileToClipboard()

            Case "CopyPathToClipboard"
                If Not String.IsNullOrWhiteSpace(Current_Image_Path) Then
                    Try
                        Clipboard.SetText(Current_Image_Path)
                        lbl_Status.Text = Localization.T("Путь скопирован в буфер")
                    Catch
                    End Try
                End If

            Case "ShowProperties"
                ShowFileDetailsDialog()

            Case "TriggerOcr"
                RunOcrHotkeyOrRotate()

            Case "CaptureVideoFrame"
                CaptureCurrentVideoFrame()

            Case "ReloadFile"
                ReadShowMediaFile(Mode_SetFile)

        End Select
    End Sub

    ''' <summary>The catalog's seek actions are 5 s and 30 s as named (the keyboard's short/long steps are the
    ''' profile's own, 3 s and 60 s by default, and stay the keyboard's). The same applicability gate and the same
    ''' step as the keys, so a drag in progress or a stream that cannot seek answers the way the keys do.</summary>
    Private Sub GestureSeek(forward As Boolean, seconds As Integer)
        Dim actionId As String = If(forward, "seekFwdShort", "seekBackShort")
        If Not PlaybackActionApplicable(actionId) Then
            lbl_Status.Text = Localization.T("Нет воспроизводимого видео")
            Return
        End If
        SeekByStep(forward, seconds, actionId)
    End Sub

    ''' <summary>Mirrors the picture on screen left-to-right. The same bookkeeping as the turn on R
    ''' (<see cref="RotateActiveImage"/>): an animation video cannot be mirrored, the mutated picture is never
    ''' kept for a flip back, a first frame of a long animation stays as the user left it, and the OCR overlay
    ''' belongs to the other orientation. A flip does not change the pixel size, so the zoom needs no re-placing.</summary>
    Private Sub FlipActiveImageHorizontal()
        If IsAnimationVideoActive() Then Return
        Try
            Dim flipped As Boolean = False
            If is_Second_PictureBox_Active Then
                If is_PictureBox2_Visible AndAlso Picture_Box_2.Image IsNot Nothing Then
                    Picture_Box_2.Image.RotateFlip(RotateFlipType.RotateNoneFlipX)
                    Picture_Box_2.Invalidate()
                    MarkBoxPictureMutated(2)
                    flipped = True
                End If
            Else
                If is_PictureBox1_Visible AndAlso Picture_Box_1.Image IsNot Nothing Then
                    Picture_Box_1.Image.RotateFlip(RotateFlipType.RotateNoneFlipX)
                    Picture_Box_1.Invalidate()
                    MarkBoxPictureMutated(1)
                    flipped = True
                End If
            End If
            If flipped Then
                OnActiveImageFlipped()
                HoldAnimationPreview()
            End If
        Catch ex As Exception
            AppFileLogger.LogException("FlipActiveImageHorizontal", ex)
        End Try
    End Sub

    Private Sub CopyCurrentFileToClipboard()
        Dim path As String = Current_Image_Path
        If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then Return
        Try
            Dim files As New System.Collections.Specialized.StringCollection()
            files.Add(path)
            Clipboard.SetFileDropList(files)
            lbl_Status.Text = Localization.T("Файл скопирован в буфер")
        Catch ex As Exception
            AppFileLogger.LogException("CopyCurrentFileToClipboard", ex)
        End Try
    End Sub

    ''' <summary>Saves the frame on screen (the CAPTURE-OUTPUT frame kind, <see cref="VideoFrameCapture"/>). The
    ''' player writes its own snapshot into the temporary folder on this thread; encoding and publication run off it,
    ''' because the chosen folder may be a slow share.</summary>
    Private Async Sub CaptureCurrentVideoFrame()
        Try
            If vlc_Media_Player Is Nothing OrElse Not is_Vlc_Playing Then Return
            ' No decrypted byte reaches the disk, a frame of a protected video included.
            If SecureBlocksWritingAction() Then Return

            Dim captured As Date = Date.Now
            Dim snapshot As String = Path.Combine(Path.GetTempPath(), "fms-frame-" & Guid.NewGuid().ToString("N") & ".png")
            If Not vlc_Media_Player.TakeSnapshot(0UI, snapshot, 0UI, 0UI) Then
                NotifyVideoFrameNotSaved()
                Return
            End If
            Dim folders = VideoFrameCapture.Destinations(GetModernPreferences().VideoFramesFolder,
                                                         VideoFrameCapture.DefaultFolder(), VideoFrameCapture.DownloadsFolder())
            Dim saved As SavedVideoFrame = Await Task.Run(Function() VideoFrameCapture.Save(snapshot, captured, folders))
            If IsDisposed Then Return
            If saved Is Nothing Then
                NotifyVideoFrameNotSaved()
            ElseIf saved.FellBack Then
                Notify(Localization.TF("Нужная папка недоступна. Кадр сохранён: {0}", Localization.LtrValue(saved.FilePath)), NotifyLevel.Warning)
            Else
                Notify(Localization.TF("Кадр сохранён: {0}", Localization.LtrValue(saved.FilePath)), NotifyLevel.Info)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("CaptureCurrentVideoFrame", ex)
            If Not IsDisposed Then NotifyVideoFrameNotSaved()
        End Try
    End Sub

    Private Sub NotifyVideoFrameNotSaved()
        Notify(Localization.T("Не удалось сохранить кадр"), NotifyLevel.Error)
    End Sub

End Class
#End If
