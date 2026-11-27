Option Strict On

Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.Win32
Imports System.Diagnostics

Partial Public Class Main_Form

    Private Sub Form1_KeyDown(sender As Object, e As KeyEventArgs) Handles MyBase.KeyDown
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1240: keyb: " & e.KeyCode.ToString)
        KeybUse(e, GetWas_slideshow())
    End Sub

    Public Function GetWas_slideshow() As Boolean
        Return Is_slide_show_mode
    End Function

    ''' <summary>The key of the last WM_KEYDOWN this window saw, and whether Windows marked
    ''' it as an auto-repeat - KeyEventArgs does not carry that bit (audit 047, C-20).</summary>
    Private last_KeyDown_Code As Keys = Keys.None
    Private last_KeyDown_Was_Repeat As Boolean

    ''' <summary>
    ''' Reads the repeat bit off the raw message before the key becomes a KeyDown event.
    ''' ProcessCmdKey runs for every key-down aimed at this window or any control on it
    ''' (a child passes it up to its parent), ahead of KeyPreview. Nothing is consumed here.
    ''' </summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Const WM_KEYDOWN As Integer = &H100
        Const WM_SYSKEYDOWN As Integer = &H104
        If msg.Msg = WM_KEYDOWN OrElse msg.Msg = WM_SYSKEYDOWN Then
            last_KeyDown_Code = keyData And Keys.KeyCode
            last_KeyDown_Was_Repeat = KeyRouting.IsAutoRepeat(msg.LParam.ToInt64())
#If Not NETFRAMEWORK Then
            ' A toast over the media (124 UX-207) goes with the next key - never an auto-repeat of the key that raised it.
            If Not last_KeyDown_Was_Repeat Then DismissNotifyToast()
            ' The card is above panel focus mode in the Escape ladder. Its scroll keys also
            ' precede user bindings, so reading help never navigates or sorts the hidden file.
            If Not ChromeMenu.PopupVisible AndAlso help_Card IsNot Nothing AndAlso help_Card.Visible Then
                If help_Card.TryWelcomeKey(keyData) Then Return True
                If keyData = Keys.Escape Then
                    If Not last_KeyDown_Was_Repeat Then RunEscapeStep()
                    Return True
                End If
                If keyData = (keyData And Keys.KeyCode) AndAlso help_Card.TryScrollKey(keyData) Then Return True
            End If
            ' F10 enters the floating chrome's focus mode, and while it is on the chrome owns the keys
            ' (002 section 5). Never an auto-repeat: holding F10 must not flip the mode back and forth.
            If Not last_KeyDown_Was_Repeat AndAlso ChromeHandleKey(keyData) Then Return True
            If last_KeyDown_Was_Repeat AndAlso (chrome_Keyboard_Mode OrElse chrome_F10_Pending) Then Return True
#End If
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Function IsAutoRepeatOf(keyCode As Keys) As Boolean
        Return last_KeyDown_Was_Repeat AndAlso last_KeyDown_Code = keyCode
    End Function

    ''' <summary>A key-down that bypassed ProcessCmdKey (an ActiveX host with focus) must
    ''' not inherit a stale "repeat" and be swallowed: the release clears it.</summary>
    Private Sub Form1_KeyUp(sender As Object, e As KeyEventArgs) Handles MyBase.KeyUp
        If e.KeyCode = last_KeyDown_Code Then last_KeyDown_Was_Repeat = False
#If Not NETFRAMEWORK Then
        ' The F10 the chrome took must not reach Windows as "open the system menu".
        If ChromeSwallowKeyUp(e.KeyCode) Then e.Handled = True
        ' Likewise the Menu key / Shift+F10 the viewer took for its media menu (UX-104 of 123): Windows
        ' raises its own context-menu message from the key-up unless the key-up is handled.
        If media_Menu_Key_Pending AndAlso (e.KeyCode = Keys.Apps OrElse e.KeyCode = Keys.F10) Then
            media_Menu_Key_Pending = False
            e.Handled = True
        End If
#End If
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>The Menu key / Shift+F10 went down here and its key-up is still to come (UX-104 of 123).</summary>
    Private media_Menu_Key_Pending As Boolean
#End If

    Private Shared Function RecipientSlotFromKey(keyCode As Keys) As Integer
        Select Case keyCode
            Case Keys.D1, Keys.NumPad1 : Return 1
            Case Keys.D2, Keys.NumPad2 : Return 2
            Case Keys.D3, Keys.NumPad3 : Return 3
            Case Keys.D4, Keys.NumPad4 : Return 4
            Case Keys.D5, Keys.NumPad5 : Return 5
            Case Keys.D6, Keys.NumPad6 : Return 6
            Case Keys.D7, Keys.NumPad7 : Return 7
            Case Keys.D8, Keys.NumPad8 : Return 8
            Case Keys.D9, Keys.NumPad9 : Return 9
            Case Keys.D0, Keys.NumPad0 : Return 10
            Case Else : Return 0
        End Select
    End Function

    Public Sub KeybUse(e As KeyEventArgs, was_Slide_Show_Mode As Boolean)
#If Not NETFRAMEWORK Then
        If PdfReaderOwnsInput(e) Then Return
        If EpubReaderOwnsInput(e) Then Return
        If HtmlViewOwnsInput(e) Then Return
        If TextEditorOwnsInput(e) Then Return
        ' KeybUse is also called directly by forwarding windows, without ProcessCmdKey.
        If Not ChromeMenu.PopupVisible AndAlso help_Card IsNot Nothing AndAlso help_Card.Visible AndAlso
           e.KeyData = e.KeyCode AndAlso help_Card.TryScrollKey(e.KeyCode) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
#End If
        ' INPUT-CHORD 0.6 rule 6: the editable folder box takes every key while it has the focus. Asked once, because
        ' the holds below would otherwise take a key from the text being typed. Escape and F1 / F10 stay the viewer's
        ' fixed keys: none of them can be bound.
        Dim folder_Box_Has_Keyboard As Boolean = cmbox_Media_Folder.Visible AndAlso Me.cmbox_Media_Folder.Focused
        ' A key that moves, copies or deletes the file acts once per press (audit 047,
        ' C-20): each auto-repeat that arrived after the previous operation had finished
        ' took the next file, so one long press sorted a run of files nobody had looked at.
        ' Swallowed, so the repeat does not reach a focused control either - the folder box
        ' excepted, where a held key types or deletes as in any text field.
#If Not NETFRAMEWORK Then
        If resource_Pending IsNot Nothing AndAlso Not (folder_Box_Has_Keyboard AndAlso e.KeyCode <> Keys.Escape) Then
            If e.KeyCode = Keys.Escape Then LeaveResource()
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
        ' Asked about the ACTION the press resolves to, after the custom map (audit
        ' 057.S05-5): a key list let a custom key bound to "delete" or a slot repeat, and
        ' took the repeat away from "next file" rebound onto a digit.
        Dim destructive_Press As Boolean = CustomHotkeys.IsDestructivePress(custom_Hotkeys, e.KeyData)
#Else
        Dim destructive_Press As Boolean = KeyRouting.IsDestructiveKey(e.KeyCode)
#End If
        If destructive_Press AndAlso IsAutoRepeatOf(e.KeyCode) AndAlso Not folder_Box_Has_Keyboard Then
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If

#If Not NETFRAMEWORK Then
        ' A solid archive is being unpacked (010 §5.2): Esc stops it, and until it opens the
        ' other keys are held - the picture on screen is still the PREVIOUS folder's, and a
        ' flip or a delete meant for the archive would land on that. Typing in the folder box
        ' is left alone (Enter there is itself a change of context and cancels the open), and
        ' Ctrl/Alt chords go to Windows as always (Alt+F4 must still close the window).
        If IsArchiveOpenPending() AndAlso Not e.Control AndAlso Not e.Alt AndAlso
           Not (e.KeyCode <> Keys.Escape AndAlso folder_Box_Has_Keyboard) Then
            If e.KeyCode = Keys.Escape Then CancelPendingArchiveOpen(announce:=True)
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If
#End If

        If folder_Box_Has_Keyboard Then
            SlideShowStop()
            is_Slide_Show_Random_Mode = False
            If e.KeyCode = Keys.Enter AndAlso cmbox_Media_Folder.Text <> "" Then
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1300: Enter pressed")
#If Not NETFRAMEWORK Then
                ' A typed folder leaves an open archive, like every other change of folder
                ' (audit 052 A-13/G-06) - and before Current_Folder_Path is overwritten,
                ' which is what the archive mode is recognised by.
                LeaveArchiveUnlessShowing(cmbox_Media_Folder.Text)
                ' A server folder still connecting is dropped, or it would land over the typed one.
                If resource_Pending IsNot Nothing Then LeaveResource()
                ' An address like sftp://user@host/path is a resource, not a folder to read.
                If TryOpenAsResourceLocator(cmbox_Media_Folder.Text) Then Exit Sub
#End If
                Current_Folder_Path = cmbox_Media_Folder.Text
                ReadShowMediaFile(Mode_FolderAndFile)
            Else
                Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1302: key skip - in editing")
            End If
            Exit Sub
        End If

#If Not NETFRAMEWORK Then
        ' Modern: the user's own shortcuts come first, so a rebinding really does win over
        ' the key it was moved off (§3.5) - and first means before the unconfigured-slot
        ' return below too: "5" bound to "next file" did nothing while slot 5 had no folder
        ' (audit 047, C-19). Costs one dictionary lookup and returns False immediately for
        ' a profile that has never opened the shortcuts dialog.
        If TryHandleCustomHotkey(e, was_Slide_Show_Mode) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If

        ' Modern: the playback extras (119 Ф-1..Ф-5) are asked BEFORE the Ctrl/Alt gate,
        ' because three of the seek chords ARE Ctrl/Alt chords the historical map never
        ' accepted (MainMapAccepts rejects every Ctrl/Alt combination). Returns False
        ' when no media of the right kind is playing, so Shift+Left, Ctrl+Left, "." and
        ' the rest fall through to exactly the behaviour they have today - the same
        ' "do not steal a key you cannot use" rule TryHandleTrackKey documents.
        If TryHandlePlaybackKey(e) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If

        ' A text document's Ctrl+A / Ctrl+C (124 UX-216): also a Ctrl chord the historical map never accepted, and
        ' for the same reason asked here. Only while a text document is on screen - nowhere else is the chord taken.
        If TryHandleTextSelectionKey(e) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If

        ' Menu key / Shift+F10: the media menu of the current file, from the viewer's main mode (UX-104
        ' of 123; inside the F10 panel mode the chrome already took these in ProcessCmdKey). Asked before
        ' the Ctrl/Alt gate and the main map, so it neither stops the slideshow by itself nor reaches the
        ' historical dispatch. A held key opens the menu once; its key-up is swallowed in Form1_KeyUp so
        ' Windows does not add a WM_CONTEXTMENU of its own on top.
        If CustomHotkeys.IsMediaMenuKey(e.KeyData) Then
            media_Menu_Key_Pending = True
            If Not IsAutoRepeatOf(e.KeyCode) Then ShowMediaMenuFromKeyboard()
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If
#End If

        ' The historical map was written for bare keys and Shift. Ctrl and Alt were never
        ' looked at, so Alt+F4 opened the file chooser - and, handled, kept the window open
        ' - Alt+Space flipped a file, Ctrl+1 moved one and Alt+D deleted one (audit 047,
        ' C-10). Such a combination is left to Windows and the focused control.
#If Not NETFRAMEWORK Then
        If e.Control AndAlso Not e.Alt AndAlso Not e.Shift AndAlso (e.KeyCode = Keys.Home OrElse e.KeyCode = Keys.End) Then
            SlideShowStop()
            JumpTo(If(e.KeyCode = Keys.Home, 0, total_File_Count - 1), If(e.KeyCode = Keys.Home, "первый файл", "последний файл"))
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
#End If
        If Not KeyRouting.MainMapAccepts(e.KeyData) Then Exit Sub

        ' An unconfigured recipient key is not an action. In particular, do not stop
        ' the slideshow or show a status message for a slot that has no destination.
        Dim recipient_Slot As Integer = RecipientSlotFromKey(e.KeyCode)
        If recipient_Slot <> 0 AndAlso Not IsRecipientSlotConfigured(recipient_Slot) Then Return

#If Not NETFRAMEWORK Then
        ' Esc is a ladder, not a close key (UX-101 of 123): one press undoes the one layer that is on
        ' top. It is answered HERE - before the SlideShowStop below, which used to run for Esc too, so a
        ' slideshow was stopped and the window closed by the same press. A held key peels one layer only.
        If e.KeyData = Keys.Escape Then
            ' A stroke in progress is what Esc undoes first (FMSWIN-0386 3.7): that press does nothing else.
            If CancelGesture() Then
                e.Handled = True
                e.SuppressKeyPress = True
                Return
            End If
            If Not IsAutoRepeatOf(Keys.Escape) Then RunEscapeStep()
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
        ' A reference card taller than the window scrolls with the plain navigation keys while it is up
        ' (UX-115 of 123) - they would otherwise flip files unseen behind it.
        If help_Card IsNot Nothing AndAlso help_Card.Visible AndAlso e.KeyData = e.KeyCode AndAlso help_Card.TryScrollKey(e.KeyCode) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
#End If

#If Not NETFRAMEWORK Then
        ' MEDIA-VIEWER 1.0 rule 5: a manual-navigation key (next/prev/random/jump, a
        ' rebound one included - the custom map ran above) continues a running show and
        ' restarts its timer; every other key keeps the historical stop. The custom map
        ' itself made its own decision above, so here only the factory spellings count.
        If CustomHotkeys.NavigationActionOfFactoryKey(e.KeyData).Length > 0 Then
            ManualNavigationStopsShow()
        Else
            SlideShowStop()
            is_Slide_Show_Random_Mode = False
        End If
#Else
        SlideShowStop()
        is_Slide_Show_Random_Mode = False
#End If

#If Not NETFRAMEWORK Then

        ' Modern: NumPad +/-/*// zoom (spec 4.3). Checked before the maps below and
        ' independent of Shift, and it only claims those four grey keys - NumPad 0..9
        ' stay with sorting, the arrows stay navigation. Returns False for anything
        ' else, so every historical binding falls through untouched.
        If TryHandleDocumentKey(e) Then
            e.Handled = True
            e.SuppressKeyPress = True
            Exit Sub
        End If
        If TryHandleZoomKey(e) Then
            e.Handled = True
            Exit Sub
        End If

        ' Modern: A / V cycle the audio / subtitle track (O-ISO-7). Both only fire
        ' while VLC is playing a file that HAS a choice - TryHandleTrackKey returns
        ' False otherwise, so neither letter is stolen from a future binding, and on
        ' an image they do nothing at all.
        If TryHandleTrackKey(e) Then
            e.Handled = True
            Exit Sub
        End If
#End If

        ' Set for every key this method claims; the suppression at the bottom depends on
        ' it (see there for why).
        Dim key_Handled As Boolean = True

        If e.Shift Then
            Select Case e.KeyCode
                Case Keys.PageDown
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1600: +100")
                    JumpBy(100, "+100 файлов")
                Case Keys.PageUp
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1610: -100")
                    JumpBy(-100, "-100 файлов")
                Case Keys.R
                    ' Counter-clockwise rotate (stable binding, independent of OCR).
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1615: Shift+R rotate CCW")
                    RotateActiveImage(False)
                Case Keys.T
                    ' Toggle OCR auto-mode (enables the feature if it was off).
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1616: Shift+T toggle auto OCR")
                    If ocr_Settings IsNot Nothing Then ToggleOcrAutoMode()
#If Not NETFRAMEWORK Then
                ' Shift+DEL deletes past the Recycle Bin - the Explorer idiom, and the one
                ' gesture that says "I mean it" without a trip to the settings window. The
                ' flag lives for this one call only, whatever the outcome (C-15).
                Case Keys.Delete, Keys.D
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1617: Shift+Del - permanent delete")
                    DeleteCurrentFilePermanently()
                ' Shift + digit COPIES into the same slot the bare digit moves into: the
                ' one thing that used to require a trip to the settings window and back.
                ' Top row only, deliberately - with NumLock on, Windows drops NumLock
                ' while Shift is held, so Shift+NumPad1 arrives as Keys.End and
                ' Shift+NumPad0 as Keys.Insert. Promising numpad here would be a lie, so
                ' the help says "Shift + a top-row digit".
                Case Keys.D1
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1401: copy 01")
                    ExecuteRecipientAction(1, RecipientActionKind.Copy)
                Case Keys.D2
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1411: copy 02")
                    ExecuteRecipientAction(2, RecipientActionKind.Copy)
                Case Keys.D3
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1421: copy 03")
                    ExecuteRecipientAction(3, RecipientActionKind.Copy)
                Case Keys.D4
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1431: copy 04")
                    ExecuteRecipientAction(4, RecipientActionKind.Copy)
                Case Keys.D5
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1441: copy 05")
                    ExecuteRecipientAction(5, RecipientActionKind.Copy)
                Case Keys.D6
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1451: copy 06")
                    ExecuteRecipientAction(6, RecipientActionKind.Copy)
                Case Keys.D7
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1461: copy 07")
                    ExecuteRecipientAction(7, RecipientActionKind.Copy)
                Case Keys.D8
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1471: copy 08")
                    ExecuteRecipientAction(8, RecipientActionKind.Copy)
                Case Keys.D9
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1481: copy 09")
                    ExecuteRecipientAction(9, RecipientActionKind.Copy)
                Case Keys.D0
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1491: copy 0")
                    ExecuteRecipientAction(10, RecipientActionKind.Copy)
#End If
                Case Else
                    key_Handled = False
            End Select
        Else
            Select Case e.KeyCode
#If Not NETFRAMEWORK Then
                ' Enter on a locked container is the explicit unlock action - and ONLY
                ' there: everywhere else Enter has never done anything in this window, so
                ' this takes nothing away (026_SPECIFICATION_SECURE_CONTAINER_FD_SEC_DOTNET10.md §3.3).
                ' It is the catalogue action "openContent" since 123 (UX-112): a key the user moved
                ' it to ends in the same RunOpenContentAction through RunHotkeyAction.
                Case Keys.Enter
                    If Not RunOpenContentAction() Then key_Handled = False
#End If
                Case Keys.PageDown, Keys.Next
#If Not NETFRAMEWORK Then
                    If IsPdfDocumentShown() Then
                        PdfNextPage()
                    ElseIf IsTextDocumentShown() Then
                        ScrollTextPages(1)
                    Else
                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1310: to next file")
                        ReadShowMediaFile(Mode_Next)
                    End If
#Else
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1310: to next file")
                    ReadShowMediaFile(Mode_Next)
#End If
                Case Keys.PageUp
#If Not NETFRAMEWORK Then
                    If IsPdfDocumentShown() Then
                        PdfPrevPage()
                    ElseIf IsTextDocumentShown() Then
                        ScrollTextPages(-1)
                    Else
                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1320: to prev file")
                        ReadShowMediaFile(Mode_Prev)
                    End If
#Else
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1320: to prev file")
                    ReadShowMediaFile(Mode_Prev)
#End If
                Case Keys.Space, Keys.Right, Keys.BrowserForward
#If Not NETFRAMEWORK Then
                    ' VIEWER-KEYBOARD (INPUT-PARITY 0.4): on media LibVLC is playing, Space is play/pause and
                    ' the plain arrows seek the medium step (10 s by default) - the file moves stay on
                    ' PageUp/PageDown and the browser keys below keep their historical meaning.
                    If PlayingMediaOwnsThePlainNavigationKeys() Then
                        If e.KeyCode = Keys.Space Then
                            If Not IsAutoRepeatOf(e.KeyCode) Then RunPlaybackAction("playPause")
                        Else
                            RunPlaybackAction("seekFwdMedium")
                        End If
                        Exit Select
                    End If
#End If
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1310: to next file")
                    ReadShowMediaFile(Mode_Next)
                Case Keys.P, Keys.Left, Keys.B, Keys.BrowserBack, Keys.Back
#If Not NETFRAMEWORK Then
                    If PlayingMediaOwnsThePlainNavigationKeys() AndAlso e.KeyCode = Keys.Left Then
                        RunPlaybackAction("seekBackMedium")
                        Exit Select
                    End If
#End If
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1320: to prev file")
                    ReadShowMediaFile(Mode_Prev)
                Case Keys.Y
                    ReadShowMediaFile(Mode_ForRandom)
                Case Keys.S
                    ' Pass what the slideshow state was BEFORE this method stopped it.
                    SetSlideShow(was_Slide_Show_Mode)
                Case Keys.F6
                    RenameCurrentFileFromKeyboard()

                Case Keys.F7
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1645: F7 - Toggle fullscreen")
                    ToggleFullScreenMode()

                Case Keys.F11
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1645: F11 - Toggle super fullscreen")
                    ToggleSuperFullScreenMode()

#If Not NETFRAMEWORK Then
                ' VIEWER-KEYBOARD (INPUT-PARITY 0.4): F is the family's fullscreen key; F7 stays as the
                ' inherited Windows alias. G opens the thumbnail panel beside F3.
                Case Keys.F
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1646: F - Toggle fullscreen")
                    ToggleFullScreenMode()

                Case Keys.G
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1647: G - image panel")
                    ShowImagePanelForm()
#End If

                Case Keys.I, Keys.F5
                    SetRandomSlideShow(was_Slide_Show_Mode)
                Case Keys.Home, Keys.H, Keys.BrowserHome
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1370: to first file")
                    JumpTo(0, "первый файл")
                Case Keys.End, Keys.E, Keys.L, Keys.BrowserStop
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1380: to last file")
                    JumpTo(total_File_Count - 1, "последний файл")
                Case Keys.F4
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1385: choose file")
                    Choose_file()
#If NETFRAMEWORK Then
                Case Keys.F
                    ' The frozen leg keeps its historical F (the picker); the modern leg moved F to
                    ' fullscreen above, per VIEWER-KEYBOARD.
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1385: choose file")
                    Choose_file()
#End If
                Case Keys.N
#If Not NETFRAMEWORK Then
                    If IsTextDocumentShown() OrElse IsPdfDocumentShown() OrElse IsContentPlaceholderShown() Then
                        ReadShowMediaFile(Mode_Next)
                        Exit Select
                    End If
#End If
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1386: jump to number")
                    Jump_To_file_Number()
                Case Keys.D, Keys.Delete
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1390: to delete")
                    ReadShowMediaFile(Mode_Delete)
                Case Keys.D1, Keys.NumPad1
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1400: 01")
                    PoMove(1)
                Case Keys.D2, Keys.NumPad2
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1410: 02")
                    PoMove(2)
                Case Keys.D3, Keys.NumPad3
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1420: 03")
                    PoMove(3)
                Case Keys.D4, Keys.NumPad4
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1430: 04")
                    PoMove(4)
                Case Keys.D5, Keys.NumPad5
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1440: 05")
                    PoMove(5)
                Case Keys.D6, Keys.NumPad6
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1450: 06")
                    PoMove(6)
                Case Keys.D7, Keys.NumPad7
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1460: 07")
                    PoMove(7)
                Case Keys.D8, Keys.NumPad8
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1470: 08")
                    PoMove(8)
                Case Keys.D9, Keys.NumPad9
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1480: 09")
                    PoMove(9)
                Case Keys.D0, Keys.NumPad0
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1490: 0")
                    PoMove(10)
                Case Keys.R
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1500: Rotate CW")
                    RotateActiveImage(True)
                Case Keys.T
                    RunOcrHotkeyOrRotate()
                Case Keys.Up
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1580: -10")
                    JumpBy(-10, "-10 файлов")
                Case Keys.Down
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1590: +10")
                    JumpBy(10, "+10 файлов")
                Case Keys.F1
                    ShowFirstRunHelp()
                Case Keys.F2
                    ShowSettingsWindow()
                Case Keys.F3
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1630: F5")
                    ShowImagePanelForm()
                Case Keys.U
                    Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1640: UnDo")
                    Undo()
                Case Keys.Escape, Keys.X, Keys.Q
                    If is_Full_Screen_Mode Then
                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1641: ESC to normal")
                        is_Full_Screen_Mode = False
                        SetViewSizes()
                    Else
                        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1642: ESC to close")
                        Me.Close()
                    End If
                Case Else
                    key_Handled = False
            End Select
        End If

        ' KeyPreview only lets the form see the key FIRST - without this it travels on
        ' to the focused control as well. Toolbar buttons keep focus after a click, so
        ' Space used to flip the file here and then fire the button's Click: two actions
        ' from one press (with btn_Slideshow: stop, flip, start again).
        If key_Handled Then
            e.Handled = True
            e.SuppressKeyPress = True
        End If
    End Sub

    ''' <summary>F6 - rename, with the status line the empty case needs. A method rather
    ''' than an inline branch because a custom shortcut can be bound to the same action
    ''' (§3.5) and the two must not drift apart.</summary>
    Private Sub RenameCurrentFileFromKeyboard()
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1340: to rename")
        If Not String.IsNullOrEmpty(Current_File_Name) Then
            RenameCurrentFile()
        Else
            lbl_Status.Text = Localization.T("! Нет файла для переименования")
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1350: No file to rename")
        End If
    End Sub

    ''' <summary>T - when the OCR feature is on it runs OCR/translate (or toggles the
    ''' overlay); when it is off it keeps its legacy meaning of counter-clockwise rotate,
    ''' which is also always available on Shift+R.</summary>
    Private Sub RunOcrHotkeyOrRotate()
        If ocr_Settings IsNot Nothing AndAlso ocr_Settings.Enabled Then
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1540: T -> OCR/translate")
            TriggerOcrHotkey()
        Else
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1540: T -> Rev Rotate (OCR off)")
            RotateActiveImage(False)
        End If
    End Sub

    ''' <summary>F1 - the first-run help card.</summary>
    Private Sub ShowFirstRunHelp()
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1620: F1 help")
#If Not NETFRAMEWORK Then
        ' Modern: F1 is the reference card (UX-115 of 123), built from the live shortcut map; the playful
        ' introduction stays on the first-run screen, which is the label this key used to bring back.
        ToggleHelpCard()
#Else
        lbl_Help_Info.Visible = True
        lbl_Help_Info.BringToFront()
#End If
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>The F1 reference card, created on first use (UX-115 of 123).</summary>
    Private help_Card As HelpCardPanel

    ''' <summary>Either help surface is on screen: the first-run introduction or the reference card.</summary>
    Private Function IsHelpCardUp() As Boolean
        If help_Card IsNot Nothing AndAlso help_Card.Visible Then Return True
        ' The first-run label sits at the very BACK of the media panel and stays "Visible" behind the first
        ' picture - it is a layer only while nothing is shown over it, or Esc would "close" a card nobody sees.
        Return lbl_Help_Info.Visible AndAlso Not is_PictureBox1_Visible AndAlso Not is_PictureBox2_Visible AndAlso Not is_Vlc_Playing
    End Function

    ''' <summary>F1: shows the reference card, or hides it when it is already up.</summary>
    Private Sub ToggleHelpCard()
        If help_Card IsNot Nothing AndAlso help_Card.Visible Then
            HideHelpCard()
            Return
        End If
        If panel_Media Is Nothing Then Return
        If help_Card Is Nothing Then
            help_Card = New HelpCardPanel() With {.Dock = DockStyle.Fill, .AllowDrop = True}
            AddHandler help_Card.CloseRequested, Sub() HideHelpCard()
            AddHandler help_Card.WelcomeRequested,
                Sub()
                    HideHelpCard()
                    ShowWelcome()
                End Sub
            ' Like the first-run label: a drop over the card opens the file instead of showing "no-drop".
            AdmitLowerIntegrityMessages(help_Card)
            AddHandler help_Card.DragEnter, AddressOf Form1_DragEnter
            AddHandler help_Card.DragDrop, AddressOf Form1_DragDrop
            panel_Media.Controls.Add(help_Card)
        End If
        lbl_Help_Info.Visible = False
        help_Card.SetContent(HelpCardRows.Build(custom_Hotkeys))
        help_Card.BringToFront()
        help_Card.Visible = True
    End Sub

    ''' <summary>Hides whichever help surface is up (Esc, a click, F1 again).</summary>
    Private Sub HideHelpCard()
        If help_Card IsNot Nothing Then help_Card.Visible = False
        lbl_Help_Info.Visible = False
        lbl_Help_Info.Hide()
    End Sub

    ''' <summary>The language changed under an open card: redraw it in the new one.</summary>
    Private Sub RefreshHelpCardLanguage()
        If help_Card IsNot Nothing AndAlso help_Card.Visible Then help_Card.SetContent(HelpCardRows.Build(custom_Hotkeys))
    End Sub
#End If

#If Not NETFRAMEWORK Then
    ''' <summary>What is on top right now, for <see cref="EscapeLadder"/>. Reads state only.</summary>
    Private Function CaptureEscapeState() As EscapeLadder.State
        Dim state As New EscapeLadder.State
        state.PopupOpen = ChromeMenu.PopupVisible
        state.HelpCardShown = IsHelpCardUp()
        state.KeyboardModeOn = chrome_Keyboard_Mode
        state.TextSelectionShown = HasTextSelection()
        state.OcrOverlayShown = ocr_Settings IsNot Nothing AndAlso ocr_Overlay_Visible AndAlso
                                CurrentDocBelongsToCurrentFile() AndAlso current_Overlay_Document.Blocks.Count > 0
        state.ZoomedOrPanned = zoom_Mode_Free
        state.SlideshowRunning = Is_slide_show_mode
        state.FullScreen = is_Full_Screen_Mode
        state.Connecting = resource_Connect_Cancel IsNot Nothing
        Return state
    End Function

    ''' <summary>One Esc: undoes the single layer <see cref="EscapeLadder.[Next]"/> names (UX-101 of 123);
    ''' with nothing left the window closes, as Esc always did outside full screen (Q123-1).</summary>
    Private Sub RunEscapeStep()
        Dim rung As EscapeLadder.Rung = EscapeLadder.Next(CaptureEscapeState())
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1641: ESC -> " & rung.ToString())
        Select Case rung
            Case EscapeLadder.Rung.ClosePopup
                ChromeMenu.DismissPopup()
            Case EscapeLadder.Rung.CancelConnect
                CancelResourceConnect()
            Case EscapeLadder.Rung.CloseHelpCard
                HideHelpCard()
            Case EscapeLadder.Rung.LeaveKeyboardMode
                ChromeLeaveKeyboardMode()
            Case EscapeLadder.Rung.ClearTextSelection
                ClearTextSelection()
            Case EscapeLadder.Rung.HideOcrOverlay
                SetOcrOverlayVisibility(False)
            Case EscapeLadder.Rung.ZoomToFit
                ZoomToFit()
            Case EscapeLadder.Rung.StopSlideshow
                SlideShowStop()
                is_Slide_Show_Random_Mode = False
            Case EscapeLadder.Rung.LeaveFullScreen
                is_Full_Screen_Mode = False
                SetViewSizes()
            Case Else
                Me.Close()
        End Select
    End Sub
#End If

#If Not NETFRAMEWORK Then
    ''' <summary>Set by the interface-scale row of §4.1, which cannot take effect in a
    ''' window that has already been built at the old scale.</summary>
    Private settings_Restart_Requested As Boolean

    Friend Sub RequestSettingsWindowRestart()
        settings_Restart_Requested = True
    End Sub

    ''' <summary>
    ''' Rebuilds the settings window after a scale change. Hooked on FormClosed rather
    ''' than done by the dialog itself, so it covers BOTH ways the window is opened - the
    ''' modal F2 path and the modeless toolbar one - and runs off the closing stack.
    ''' </summary>
    Private Sub SettingsWindowClosed(sender As Object, e As FormClosedEventArgs)
        ' Ticket 118: resources may have been changed in the Settings window's own page. The
        ' reaction is the same one the manager dialog gets (13.4), applied whatever else the
        ' close asks for - the window instance stays alive after ShowDialog, so its record
        ' of what the user touched is still readable here.
        Dim settingsWindow As Table_Form = TryCast(sender, Table_Form)
        If settingsWindow IsNot Nothing AndAlso settingsWindow.ResourcesTouched Then
            ApplyResourceChanges(settingsWindow.SettingsRemovedResourceIds)
        End If
        HandleResetCloseIfRequested()
        If Not settings_Restart_Requested Then Return
        settings_Restart_Requested = False
        If IsDisposed OrElse Not IsHandleCreated Then Return

        BeginInvoke(New MethodInvoker(
            Sub()
                Try
                    ' ShowDialog does not dispose, and the old instance still carries the
                    ' shell it built at the previous scale - a fresh one is the point.
                    If Table_Form IsNot Nothing AndAlso Not Table_Form.IsDisposed Then Table_Form.Dispose()
                Catch ex As Exception
                    AppFileLogger.LogException("Main_Form dispose settings window", ex)
                End Try
                ShowSettingsWindow()
            End Sub))
    End Sub
#End If

    ''' <summary>Recreate if a previous modeless Show(Me) (toolbar / btn_Move_Table)
    ''' disposed the cached instance. The close hook is attached exactly once per
    ''' instance, here, because BOTH entry points come through this method.</summary>
    Friend Sub EnsureSettingsWindow()
#If Not NETFRAMEWORK Then
        ' Every way of opening the settings window comes through here first: this is the person's action for the
        ' opt-in timing of WINDOWS-UI section 9 (0 unless FMS_UI_TIMING=1; the window reports at its Shown).
        Dim opening As Long = UiTiming.Begin()
#End If
        If Table_Form Is Nothing OrElse Table_Form.IsDisposed Then
            Table_Form = New Table_Form()
#If Not NETFRAMEWORK Then
            AddHandler Table_Form.FormClosed, AddressOf SettingsWindowClosed
#End If
        End If
#If Not NETFRAMEWORK Then
        If opening <> 0 AndAlso Not Table_Form.Visible Then Table_Form.OpenTimingStarted = opening
#End If
    End Sub

    ''' <summary>F2 - the settings window.</summary>
    Private Sub ShowSettingsWindow()
#If Not NETFRAMEWORK Then
        If KitSwitch.UseKit("settings") Then
            OpenSettings(Nothing)
            Return
        End If
#End If
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1630: F2")
        EnsureSettingsWindow()
        If Table_Form.Visible Then
            PinToViewerBand(Table_Form)
            If Table_Form.WindowState = FormWindowState.Minimized Then Table_Form.WindowState = FormWindowState.Normal
#If NETFRAMEWORK Then
            Table_Form.Activate()
#Else
            Table_Form.ActivateModernSettingsOnOwnerMonitor()
#End If
        Else
#If Not NETFRAMEWORK Then
            ' Before PrepareForDisplay, whose tooltips create the window handle: a handle created at the
            ' wrong place is moved to the owner's monitor later, changes DPI and scales every control again.
            Table_Form.PrepareShowBeside(Me)
#End If
            Table_Form.PrepareForDisplay()
#If Not NETFRAMEWORK Then
            Table_Form.PrepareShowBeside(Me)
#End If
            ' Modal is no protection: an owned window still has to be put
            ' into the pinned band by hand (Main_Form.WindowPinning.vb).
            PinToViewerBand(Table_Form)
            Table_Form.ShowDialog(Me)
        End If
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>The recipients overlay's edit door (219 §4): opens the settings window already
    ''' standing on the recipients page with the destination slots grid focused, through the
    ''' window's own open-at entry - the same discipline Table_Form.RevealModernSetting rides:
    ''' the remembered context is overridden for this one open
    ''' and not rewritten, so the next plain settings open lands where it always did. The overlay
    ''' keeps its pin, its position and its visibility through the open.</summary>
    Friend Sub ShowSettingsWindowAtRecipientsGrid()
        If KitSwitch.UseKit("settings") Then
            OpenSettings("recipients", "recipients_table")
            Return
        End If
        EnsureSettingsWindow()
        Table_Form.RequestOpenAtRecipientsGrid()
        ShowSettingsWindow()
    End Sub

    Friend Sub ShowSettingsWindowAtFileManager()
        If KitSwitch.UseKit("settings") Then
            OpenSettings("file-manager", "file_manager_view_mode")
            Return
        End If
        EnsureSettingsWindow()
        Table_Form.RequestOpenAtFileManager()
        ShowSettingsWindow()
    End Sub

    ''' <summary>The "Open live broadcast" window's link (L0332): the settings window, standing on the automatic-accept row.</summary>
    Friend Sub ShowSettingsWindowAtLiveCast()
        If KitSwitch.UseKit("settings") Then
            OpenSettings("file-types", "live_auto_cast")
            Return
        End If
        EnsureSettingsWindow()
        Table_Form.RequestOpenAtLiveCast()
        ShowSettingsWindow()
    End Sub

    ''' <summary>FMSWIN-0387 P4: the External control window's T1 actions ("Open the exchange settings", "Sign in again"): the settings
    ''' window standing on the Server and resources page, at the group "external-control" under "My devices" (the exchange account of
    ''' the viewer is kept there).</summary>
    Friend Sub ShowSettingsWindowAtResources()
        If KitSwitch.UseKit("settings") Then
            OpenSettings("external-control")
            Return
        End If
        EnsureSettingsWindow()
        Table_Form.RequestOpenAtResources()
        ShowSettingsWindow()
    End Sub
#End If

    ''' <summary>F7 - the window fills the screen. Friend, and a method rather than two
    ''' lines repeated: the video's right-click menu offers the same thing, and the pair
    ''' must not drift apart.</summary>
    Friend Sub ToggleFullScreenMode()
        is_Full_Screen_Mode = Not is_Full_Screen_Mode
        ' Modern: SetViewSizes starts or stops the cursor-hide timer for every way into and out of
        ' full screen (119 Ф-6, UX-107 of 123) - this call used to be the only one that did.
        SetViewSizes()
    End Sub

    ''' <summary>F11 - full screen with the panels gone too.</summary>
    Friend Sub ToggleSuperFullScreenMode()
#If Not NETFRAMEWORK Then
        ' From the plain full screen F11 ADDS the panel-less mode and keeps full screen, and the next F11
        ' returns to the plain one (UX-106 of 123); inverting both flags here left full screen instead.
        Dim after As FullScreenRules.Modes = FullScreenRules.AfterSuperToggle(New FullScreenRules.Modes With {
            .IsFull = is_Full_Screen_Mode, .IsSuper = is_Super_Full_Screen_Mode, .SuperEnteredFromFull = super_Entered_From_Full_Screen})
        is_Full_Screen_Mode = after.IsFull
        is_Super_Full_Screen_Mode = after.IsSuper
        super_Entered_From_Full_Screen = after.SuperEnteredFromFull
#Else
        is_Full_Screen_Mode = Not is_Full_Screen_Mode
        is_Super_Full_Screen_Mode = Not is_Super_Full_Screen_Mode
#End If
        SetViewSizes()
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>The panel-less full screen was entered from the plain one (UX-106 of 123): F11 again goes back to it.</summary>
    Private super_Entered_From_Full_Screen As Boolean
#End If

    ''' <summary>Rotates the active picture 90°; clears any OCR overlay (the
    ''' pixel grid changed, so cached boxes no longer align).</summary>
    Private Sub RotateActiveImage(clockwise As Boolean)
#If Not NETFRAMEWORK Then
        ' An animation video cannot be turned, and turning the first frame under it would be undone by the next showing (spec 242 rule 21).
        If IsAnimationVideoActive() Then Return
#End If
        Dim rot As RotateFlipType = If(clockwise, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipNone)
        Try
            Dim rotated As Boolean = False
            If is_Second_PictureBox_Active Then
                If is_PictureBox2_Visible AndAlso Picture_Box_2.Image IsNot Nothing Then
                    Picture_Box_2.Image.RotateFlip(rot)
                    Picture_Box_2.Invalidate()
                    rotated = True
#If Not NETFRAMEWORK Then
                    MarkBoxPictureMutated(2)   ' no longer the file's pixels: never kept for a flip back (014 U-01)
#End If
                End If
            Else
                If is_PictureBox1_Visible AndAlso Picture_Box_1.Image IsNot Nothing Then
                    Picture_Box_1.Image.RotateFlip(rot)
                    Picture_Box_1.Invalidate()
                    rotated = True
#If Not NETFRAMEWORK Then
                    MarkBoxPictureMutated(1)
#End If
                End If
            End If
            ' Counted only when a picture really turned: the count is part of the OCR
            ' cache key, and a key that moves without the pixels would miss for nothing.
            If rotated Then
                OnActiveImageRotated(clockwise)
#If Not NETFRAMEWORK Then
                ' A turned first frame of a long animation stays as the user left it (spec 241 rule 12).
                HoldAnimationPreview()
#End If
            Else
                current_Overlay_Document = Nothing
            End If
#If Not NETFRAMEWORK Then
            ' A 90° turn swaps the pixel dimensions, and a free zoom's viewport was
            ' sized for the old aspect - re-place it at the same factor, about the
            ' panel centre. Fit needs nothing: SizeMode = Zoom letterboxes the rotated
            ' image by itself (spec 012 §6).
            If rotated AndAlso Not MediaIsAtFit() Then ApplyZoomFactor(zoom_Factor, PanelCentreAnchor())
#End If
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1505: rotated " & If(clockwise, "CW", "CCW"))
        Catch ex As Exception
            Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1530: ERR: " & ex.Message)
            ReportOperationError("E012", ex)
        End Try
    End Sub

    ' Called only from the settings grid double-click, where row z is bound to slot
    ' z (row 0 = DEL, row 10 = key "0"). Dispatch by the same rule as the keyboard:
    ' PoMove(row) directly - the former PoMove(row+1) hit the wrong slot and row 10
    ' ran PoMove(11), past the array's upper bound.
    Public Sub DoKey(ByVal keyIndex As Integer)
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1860: DoKey")

        If keyIndex = 0 Then
            ReadShowMediaFile(Mode_Delete)
        Else
            PoMove(keyIndex)
        End If
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>
    ''' The same grid row, asked to COPY - Shift + double-click on the key number. Row 0
    ''' is DEL and keeps its single meaning: a deletion has no copy.
    ''' </summary>
    Public Sub DoKeyAsCopy(ByVal keyIndex As Integer)
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1861: DoKeyAsCopy")

        If keyIndex = 0 Then
            ReadShowMediaFile(Mode_Delete)
        Else
            ExecuteRecipientAction(keyIndex, RecipientActionKind.Copy)
        End If
    End Sub
#End If

    Private Sub Picture_Box_1_KeyDown(sender As Object, e As KeyEventArgs) Handles Picture_Box_1.KeyDown
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1248: keyb on P1: " & e.KeyCode.ToString)
        KeybUse(e, GetWas_slideshow())
    End Sub

    Private Sub Picture_Box_2_KeyDown(sender As Object, e As KeyEventArgs) Handles Picture_Box_2.KeyDown
        Debug.WriteLine(Now().ToString("HH:mm:ss.ffff") & " w1249: keyb on P2: " & e.KeyCode.ToString)
        KeybUse(e, GetWas_slideshow())
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>VIEWER-KEYBOARD (INPUT-PARITY 0.4): while LibVLC owns the current file - a video or an audio
    ''' track, playing or paused - the plain navigation keys belong to the media: Space toggles play/pause and
    ''' the bare arrows seek the medium step. The gate is the playback extras' own (CanUseVideoBasics), so an
    ''' image, a document or a placeholder keeps the historical file moves.</summary>
    Private Function PlayingMediaOwnsThePlainNavigationKeys() As Boolean
        Return CanUseVideoBasics()
    End Function
#End If

End Class
