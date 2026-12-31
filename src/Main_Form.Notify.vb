Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Media
Imports System.Windows.Forms

''' <summary>
''' What the viewer tells the user, and how loudly (ticket 124 section 3.3, UX-206/UX-207/UX-209).
'''
''' One entry point, <c>Notify</c>, with a <c>NotifyLevel</c> instead of the leading "!" that used to
''' be the only carrier of severity. The status line is still a label (a hidden carrier of the chrome's status
''' item), so every one of the legacy writes - <c>lbl_Status.Text = "! .."</c>, a few hundred of them - is caught
''' by its TextChanged and classified (<c>NotifyRules.Classify</c>: a leading "!" is a warning); a caller
''' that knows better says so with Notify. Either way ONE place decides what happens next:
'''
''' - the chrome's status item is written in the level's colour (SyncChromeItem reads <c>StatusMessage</c>),
''' - a warning or an error raises a toast over the media when the status line cannot be seen (full screen without
'''   panels, a slideshow that hides it) - and an error also plays the system sound there,
''' - a modal box is never the answer to news.
'''
''' The empty state also lives here: when the last file has gone the surface itself says so and names the key that
''' goes on, instead of a black rectangle and a status line that is not visible in full screen.
''' </summary>
Partial Public Class Main_Form

    ''' <summary>A status that says "working on it" - copying, moving, restoring. The tree wrote these with the same
    ''' leading "!" as a refusal, so "!Ждите.. файл копируется" and "! Нет файла" read as one severity; a progress
    ''' line is information. The legacy marker in the string is dropped on the mainline; net48 keeps the text as it
    ''' was (the maintenance policy of CLAUDE.md).</summary>
    Private Sub SayProgress(text As String)
#If Not NETFRAMEWORK Then
        Notify(NotifyRules.Classify(text).Text, NotifyLevel.Info)
#Else
        lbl_Status.Text = text
#End If
    End Sub

#If Not NETFRAMEWORK Then

    ''' <summary>The level a caller asked for, held for the one TextChanged that its own write raises.</summary>
    Private status_Pending_Level As NotifyLevel
    Private status_Has_Pending As Boolean

    ''' <summary>The words and the level the status line shows now, and the raw text they were derived from.</summary>
    Private status_Message As New NotifyMessage(String.Empty, NotifyLevel.Info)
    Private status_Message_Source As String = String.Empty

    ''' <summary>The notice on screen (disposing it takes it down); Nothing when there is none.</summary>
    Private notice_Handle As IDisposable

    ''' <summary>The status line, as words (no "!") and a level - what the chrome paints and a screen reader reads.</summary>
    Friend ReadOnly Property StatusMessage As NotifyMessage
        Get
            If String.Equals(status_Message_Source, lbl_Status.Text, StringComparison.Ordinal) Then Return status_Message
            Return NotifyRules.Classify(lbl_Status.Text)
        End Get
    End Property

    ''' <summary>Says something to the user: the status line, and - when that cannot be seen - a toast.</summary>
    Friend Sub Notify(text As String, level As NotifyLevel)
        Dim words As String = If(text, String.Empty)
        status_Pending_Level = level
        status_Has_Pending = True
        Try
            If String.Equals(lbl_Status.Text, words, StringComparison.Ordinal) Then
                ' The same sentence said again (a second refusal): the label raises no change, so present it here.
                PresentStatus(New NotifyMessage(words, level))
            Else
                lbl_Status.Text = words
            End If
        Finally
            status_Has_Pending = False
        End Try
    End Sub

    ''' <summary>Wired to the status label's TextChanged in Form_Load: classifies every write, legacy or not.</summary>
    Private Sub StatusLabelTextChanged(sender As Object, e As EventArgs)
        Dim message As NotifyMessage = If(status_Has_Pending, New NotifyMessage(lbl_Status.Text, status_Pending_Level),
                                          NotifyRules.Classify(lbl_Status.Text))
        status_Has_Pending = False
        PresentStatus(message)
    End Sub

    Private Sub PresentStatus(message As NotifyMessage)
        status_Message = message
        status_Message_Source = lbl_Status.Text
        If message.Text.Length = 0 Then
            DismissNotifyToast()
            Return
        End If
        Dim toast As Boolean = NotifyRules.ShouldToast(message.Level, StatusLineReachable()) AndAlso CanShowToast()
        If toast Then ShowToast(message)
        If NotifyRules.ShouldPlaySound(message.Level, toast) Then
            Try
                SystemSounds.Hand.Play()
            Catch
            End Try
        End If
    End Sub

    ''' <summary>False in the modes where the status line is not on screen at all: full screen without panels, and
    ''' a slideshow whose setting hides it. (Elsewhere a changed status text reveals its panel - 125 UX-309.)</summary>
    Private Function StatusLineReachable() As Boolean
        If Not ChromeUsable() Then Return False
        If SlideshowHidesStatus() Then Return False
        Return True
    End Function

    ''' <summary>A toast needs a window to speak over: visible, not minimized, with a media area.</summary>
    Private Function CanShowToast() As Boolean
        If IsDisposed OrElse Not Visible OrElse WindowState = FormWindowState.Minimized Then Return False
        Return panel_Media IsNot Nothing AndAlso panel_Media.IsHandleCreated AndAlso panel_Media.ClientSize.Width > 0
    End Function

    ''' <summary>Raises the notice over the media area, in place of one already up (a second message never stacks).</summary>
    Private Sub ShowToast(message As NotifyMessage)
        Try
            DismissNotifyToast()
            If message.Text.Length = 0 OrElse NotifyRules.ToastMilliseconds(message.Level) <= 0 Then Return
            KitWindows.EnsureApp()
            notice_Handle = Sza.UiKit.Dialogs.KitNotices.Show(ViewerNotices.Toast(
                message, Handle, Function() panel_Media.RectangleToScreen(panel_Media.ClientRectangle)))
            ' A window shown over the viewer hands the top back to an open popup chain (L0302).
            ChromeMenu.RaiseOpenChain()
        Catch ex As Exception
            ' A toast is a courtesy over the status line: failing to raise it must never fail the action.
            AppFileLogger.LogException("Notify toast", ex)
        End Try
    End Sub

    ''' <summary>Takes the toast down. Any key does it (ProcessCmdKey) and so does the next status text.</summary>
    Friend Sub DismissNotifyToast()
        Dim shown As IDisposable = notice_Handle
        If shown Is Nothing Then Return
        notice_Handle = Nothing
        Try
            shown.Dispose()
        Catch ex As Exception
            AppFileLogger.LogException("Notify toast", ex)
        End Try
    End Sub

    ' --- the empty state (UX-209, FMSWIN-1066) --------------------------------------------------

    ''' <summary>The lines drawn on the surface while no file is shown; empty when the surface is not empty.</summary>
    Private empty_State_Lines As String() = Array.Empty(Of String)()
    Private empty_Folder_Hidden As EmptyFolderHiddenSummary = EmptyFolderHiddenSummary.Empty
    Private empty_Folder_Hidden_For As String = String.Empty
    Private ReadOnly empty_State_Buttons As New EmptyStateActionButtons()
    Private empty_State_Surface_Hooked As Boolean
    Private remote_Subfolder_Tiles_Key As String = String.Empty
    Private ReadOnly remote_Subfolder_Buttons As New List(Of Button)()
    Private remote_Subfolder_Glyph As Bitmap
    Private remote_Subfolder_Glyph_Key As String = String.Empty
    Private remote_Subfolder_Scroll_Dark As Boolean?
    Private remote_Folder_Loading_Id As Integer
    Private remote_Folder_Loading_Active As Boolean
    Private remote_Folder_Loading_Shown As Boolean
    Private remote_Folder_Loading_Target As String = String.Empty
    Private remote_Folder_Loading_Cancel As Action
    Private remote_Folder_Loading_Timer As System.Windows.Forms.Timer

    ''' <summary>Snapshot of the viewer's media-extension filter for the remote folder picker (FMSWIN-1537).</summary>
    Friend Function CurrentRemoteFolderFileFilter() As RemoteFolderFileFilter
        Dim prefs As ModernViewerPreferences = GetModernPreferences()
        Dim supported As New HashSet(Of String)(all_Supported_Extensions, StringComparer.OrdinalIgnoreCase)
        Dim docs As HashSet(Of String) = EffectiveHiddenDocumentExtensions(prefs)
        Return New RemoteFolderFileFilter(supported, docs, prefs.IncludeDocumentInNavigation)
    End Function

    ''' <summary>True while a remote folder open or navigation is in flight (FMSWIN-1537).</summary>
    Friend Function IsRemoteFolderLoading() As Boolean
        Return remote_Folder_Loading_Active
    End Function

    ''' <summary>Starts (or continues) delayed remote-folder loading feedback on the main viewer window.
    ''' Suppresses "Nothing is open" immediately and shows "Reading the folder on &lt;name&gt;.." with Cancel after 500 ms.</summary>
    Friend Function BeginRemoteFolderLoading(targetName As String,
                                             cancelAction As Action,
                                             Optional keepElapsed As Boolean = False) As Integer
        remote_Folder_Loading_Id += 1
        Dim continueShown As Boolean = keepElapsed AndAlso remote_Folder_Loading_Active AndAlso remote_Folder_Loading_Shown
        remote_Folder_Loading_Active = True
        remote_Folder_Loading_Target = If(targetName, String.Empty)
        remote_Folder_Loading_Cancel = cancelAction

        If continueShown Then
            ShowRemoteFolderLoadingUi()
            Return remote_Folder_Loading_Id
        End If

        remote_Folder_Loading_Shown = False
        empty_State_Lines = Array.Empty(Of String)()
        HideEmptyStateActionButtons()
        HideLoadingBadge()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()

        If remote_Folder_Loading_Timer Is Nothing Then
            remote_Folder_Loading_Timer = New System.Windows.Forms.Timer()
            AddHandler remote_Folder_Loading_Timer.Tick, AddressOf RemoteFolderLoadingTimerTick
        End If
        remote_Folder_Loading_Timer.Stop()
        remote_Folder_Loading_Timer.Interval = RemoteFolderLoadingRules.IndicatorDelayMs
        remote_Folder_Loading_Timer.Start()
        Return remote_Folder_Loading_Id
    End Function

    Private Sub RemoteFolderLoadingTimerTick(sender As Object, e As EventArgs)
        remote_Folder_Loading_Timer?.Stop()
        If Not remote_Folder_Loading_Active OrElse IsDisposed OrElse Disposing Then Return
        remote_Folder_Loading_Shown = True
        ShowRemoteFolderLoadingUi()
    End Sub

    Private Sub ShowRemoteFolderLoadingUi()
        If Not remote_Folder_Loading_Active OrElse IsDisposed OrElse Disposing Then Return
        Dim readingLine As String = RemoteFolderLoadingRules.ReadingText(remote_Folder_Loading_Target)
        Notify(readingLine, NotifyLevel.Info)

        Dim surface As Panel = panel_Media
        If surface Is Nothing OrElse surface.IsDisposed Then Return
        If Not empty_State_Surface_Hooked Then
            empty_State_Surface_Hooked = True
            AddHandler surface.SizeChanged, AddressOf EmptyStateSurfaceChanged
            AddHandler surface.BackColorChanged, AddressOf EmptyStateSurfaceChanged
        End If
        empty_State_Buttons.EnsureRemoteCancel(
            surface,
            True,
            Function() BuildEmptyStateActionButton("btn_Empty_Remote_Cancel", AddressOf EmptyStateRemoteCancelClicked))

        If HasVisibleMediaOnSurface(surface) Then
            empty_State_Lines = Array.Empty(Of String)()
            PositionRemoteLoadingOverlay(surface)
        Else
            HideLoadingBadge()
            empty_State_Lines = EmptyStateTextLines(EmptyFolderHiddenSummary.Empty)
            PositionEmptyStateActions()
        End If
        surface.Invalidate()
    End Sub

    Private Sub PositionRemoteLoadingOverlay(surface As Panel)
        If surface Is Nothing OrElse surface.IsDisposed Then Return
        empty_State_Buttons.HideAll()
        Dim readingLine As String = RemoteFolderLoadingRules.ReadingText(remote_Folder_Loading_Target)
        Dim badgeBounds As Rectangle = ShowRemoteFolderLoadingBadge(
            readingLine & Environment.NewLine & Localization.T("Esc - отмена"))
        Dim cancelBtn As Button = empty_State_Buttons.RemoteCancelButton
        If cancelBtn Is Nothing Then Return
        Dim designScale As Single = GetCurrentDpiScale()
        StyleEmptyStateButton(cancelBtn, surface, designScale, Math.Max(1, surface.ClientSize.Width - UiScale.Px(48, designScale)), Localization.T("Отмена"))
        Dim btnSize As Size = cancelBtn.PreferredSize
        Dim gap As Integer = UiScale.Px(12, designScale)
        Dim x As Integer = Math.Max(0, (surface.ClientSize.Width - btnSize.Width) \ 2)
        Dim y As Integer = If(badgeBounds.IsEmpty,
                              Math.Max(0, (surface.ClientSize.Height - btnSize.Height) \ 2),
                              Math.Min(Math.Max(0, surface.ClientSize.Height - btnSize.Height), badgeBounds.Bottom + gap))
        cancelBtn.Location = New Point(x, y)
        cancelBtn.Visible = True
        cancelBtn.BringToFront()
    End Sub

    Private Sub EmptyStateRemoteCancelClicked(sender As Object, e As EventArgs)
        CancelRemoteFolderLoading()
    End Sub

    ''' <summary>Ends remote-folder loading feedback only if <paramref name="loadingId"/> matches the active open/navigation.</summary>
    Friend Sub EndRemoteFolderLoading(loadingId As Integer, Optional restoreStartIfEmpty As Boolean = False)
        If loadingId <> 0 AndAlso loadingId <> remote_Folder_Loading_Id Then Return
        ClearRemoteFolderLoading(restoreStartIfEmpty)
    End Sub

    ''' <summary>Clears any active remote-folder loading timer and UI.</summary>
    Friend Sub ClearRemoteFolderLoading(Optional restoreStartIfEmpty As Boolean = False)
        remote_Folder_Loading_Timer?.Stop()
        Dim wasActive As Boolean = remote_Folder_Loading_Active OrElse remote_Folder_Loading_Shown
        remote_Folder_Loading_Active = False
        remote_Folder_Loading_Shown = False
        remote_Folder_Loading_Target = String.Empty
        remote_Folder_Loading_Cancel = Nothing
        If wasActive Then
            HideLoadingBadge()
            If empty_State_Buttons.RemoteCancelButton IsNot Nothing Then
                empty_State_Buttons.RemoteCancelButton.Visible = False
            End If
            empty_State_Lines = Array.Empty(Of String)()
            If panel_Media IsNot Nothing AndAlso Not panel_Media.IsDisposed Then panel_Media.Invalidate()
        End If
        If restoreStartIfEmpty AndAlso Not IsDisposed AndAlso Not Disposing Then
            ShowStartStateIfNothingOpened()
        End If
    End Sub

    ''' <summary>Cancels the in-flight remote folder open or navigation requested from the Cancel button or Esc.</summary>
    Friend Sub CancelRemoteFolderLoading()
        Dim cancelAction As Action = remote_Folder_Loading_Cancel
        Dim wasActive As Boolean = remote_Folder_Loading_Active
        ClearRemoteFolderLoading(restoreStartIfEmpty:=False)
        If cancelAction IsNot Nothing Then
            cancelAction.Invoke()
        ElseIf resource_Connect_Cancel IsNot Nothing Then
            CancelResourceConnect()
        End If
        If wasActive AndAlso Not IsDisposed AndAlso Not Disposing Then
            If String.IsNullOrEmpty(Current_Folder_Path) Then
                ShowStartStateIfNothingOpened()
            ElseIf IsFolderHeld() OrElse total_File_Count = 0 Then
                ShowEmptyState()
            End If
        End If
    End Sub

    Private Function HasVisibleMediaOnSurface(surface As Panel) As Boolean
        If surface Is Nothing Then Return False
        For Each child As Control In surface.Controls
            If child.Visible AndAlso
               child IsNot welcome_Invite_Button AndAlso
               child IsNot loading_Badge AndAlso
               Not IsEmptyStateActionControl(child) Then
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>Records hidden-document and archive counts from the folder/archive listing already in memory
    ''' (zero extra disk scans). Scoped to <paramref name="folderPath"/> so stale counts never leak across folders.</summary>
    Friend Sub UpdateEmptyFolderHiddenSummary(folderPath As String, excludedFileNames As IEnumerable(Of String), includeArchives As Boolean)
        empty_Folder_Hidden_For = If(folderPath, String.Empty)
        If excludedFileNames Is Nothing Then
            empty_Folder_Hidden = EmptyFolderHiddenSummary.Empty
            Return
        End If
        Dim prefs As ModernViewerPreferences = GetModernPreferences()
        Dim docExts As HashSet(Of String) = EffectiveHiddenDocumentExtensions(prefs)
        empty_Folder_Hidden = EmptyStateRules.CountHidden(
            excludedFileNames,
            all_Supported_Extensions,
            docExts,
            prefs.IncludeDocumentInNavigation,
            includeArchives)
    End Sub

    ''' <summary>The hidden-item summary for the active folder, or empty when no folder or a different folder is active.</summary>
    Friend Function CurrentEmptyFolderHiddenSummary() As EmptyFolderHiddenSummary
        If String.IsNullOrEmpty(Current_Folder_Path) Then Return EmptyFolderHiddenSummary.Empty
        If Not String.Equals(empty_Folder_Hidden_For, Current_Folder_Path, StringComparison.OrdinalIgnoreCase) Then
            Return EmptyFolderHiddenSummary.Empty
        End If
        Return empty_Folder_Hidden
    End Function

    ''' <summary>True when <paramref name="child"/> is one of the empty-state inline action buttons on panel_Media.</summary>
    Friend Function IsEmptyStateActionControl(child As Control) As Boolean
        Return empty_State_Buttons.Contains(child)
    End Function

    ''' <summary>Count of empty-state action buttons created on panel_Media.</summary>
    Friend Function CurrentEmptyStateActionCount() As Integer
        Return empty_State_Buttons.CreatedCount()
    End Function

    Private Function CurrentStartActions() As ViewerStartActions
        If remote_Folder_Loading_Active Then Return ViewerStartActions.None
        Return ViewerReachPolicy.StartActions(Not String.IsNullOrEmpty(Current_Folder_Path), ExchangeFeatures.IsEnabled())
    End Function

    ''' <summary>The first screen of a viewer started with nothing to show: what to do next instead of a black area.</summary>
    Friend Sub ShowStartStateIfNothingOpened()
        If remote_Folder_Loading_Active Then Return
        If Not String.IsNullOrEmpty(Current_Folder_Path) OrElse is_PictureBox1_Visible OrElse is_PictureBox2_Visible OrElse is_Vlc_Playing Then Return
        ShowEmptyState()
    End Sub

    Private Function EmptyStateTextLines(summary As EmptyFolderHiddenSummary) As String()
        If remote_Folder_Loading_Active Then
            If remote_Folder_Loading_Shown Then
                Return New String() {RemoteFolderLoadingRules.ReadingText(remote_Folder_Loading_Target),
                                     Localization.T("Esc - отмена")}
            End If
            Return Array.Empty(Of String)()
        End If
        If String.IsNullOrEmpty(Current_Folder_Path) Then
            Return New String() {Localization.T("Ничего не открыто"),
                                 Localization.T("Откройте папку с фотографиями и видео или перетащите файл в это окно.")}
        End If
        Dim remoteModel As RemoteFolderSurfaceModel = CurrentRemoteFolderSurfaceModel()
        If remoteModel.IsRemote Then
            Return RemoteFolderSurfaceRules.SurfaceLines(remoteModel, summary)
        End If
        Return HeldFolderLines(EmptyStateRules.Lines(summary))
    End Function

    Private Sub EmptyStateOtherComputerClicked(sender As Object, e As EventArgs)
        If ViewerCircleRuntime.Current.HasAnyActiveCircle() Then
            OpenMyDevicesWindow()
        Else
            OpenLinkDeviceFromExternal(String.Empty)
        End If
    End Sub

    Private Shared Function EffectiveHiddenDocumentExtensions(prefs As ModernViewerPreferences) As HashSet(Of String)
        Dim docs As HashSet(Of String) = prefs.DocumentExtensionSet()
        If docs.Count = 0 OrElse String.IsNullOrWhiteSpace(prefs.IncludedExtensions) Then Return docs
        Dim requested As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Try
            Using doc As System.Text.Json.JsonDocument = System.Text.Json.JsonDocument.Parse(prefs.IncludedExtensions)
                If doc.RootElement.ValueKind <> System.Text.Json.JsonValueKind.Array Then Return docs
                For Each item As System.Text.Json.JsonElement In doc.RootElement.EnumerateArray()
                    If item.ValueKind = System.Text.Json.JsonValueKind.String Then
                        requested.Add(item.GetString().ToLowerInvariant())
                    End If
                Next
            End Using
        Catch
            Return docs
        End Try
        If requested.Count > 0 Then docs.IntersectWith(requested)
        Return docs
    End Function

    ''' <summary>Draws the empty state over the (cleared) media surface: what happened, any hidden-document or
    ''' archive guidance, and inline action buttons when applicable.</summary>
    Private Sub ShowEmptyState()
        Dim summary As EmptyFolderHiddenSummary = CurrentEmptyFolderHiddenSummary()
        empty_State_Lines = EmptyStateTextLines(summary)
        EnsureEmptyStateActionButtons(summary)
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
        UpdateWelcomeInvite()
        PositionEmptyStateActions()
    End Sub

    Private Sub HideEmptyState()
        ForgetHeldFolder()
        HideEmptyStateActionButtons()
        If empty_State_Lines.Length = 0 Then Return
        empty_State_Lines = Array.Empty(Of String)()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
        UpdateWelcomeInvite()
    End Sub

    ''' <summary>Re-localizes the empty-state text and action buttons when the UI language changes.</summary>
    Friend Sub RefreshEmptyStateForLanguage()
        If remote_Folder_Loading_Active AndAlso remote_Folder_Loading_Shown Then
            ShowRemoteFolderLoadingUi()
            Return
        End If
        If empty_State_Lines.Length = 0 Then Return
        Dim summary As EmptyFolderHiddenSummary = CurrentEmptyFolderHiddenSummary()
        empty_State_Lines = EmptyStateTextLines(summary)
        EnsureEmptyStateActionButtons(summary)
        PositionEmptyStateActions()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
    End Sub

    Private Sub EnsureEmptyStateActionButtons(summary As EmptyFolderHiddenSummary)
        Dim surface As Panel = panel_Media
        If remote_Folder_Loading_Active Then
            If surface Is Nothing OrElse Not remote_Folder_Loading_Shown Then Return
            If Not empty_State_Surface_Hooked Then
                empty_State_Surface_Hooked = True
                AddHandler surface.SizeChanged, AddressOf EmptyStateSurfaceChanged
                AddHandler surface.BackColorChanged, AddressOf EmptyStateSurfaceChanged
            End If
            empty_State_Buttons.EnsureRemoteCancel(
                surface,
                True,
                Function() BuildEmptyStateActionButton("btn_Empty_Remote_Cancel", AddressOf EmptyStateRemoteCancelClicked))
            Return
        End If
        Dim start As ViewerStartActions = CurrentStartActions()
        Dim remoteModel As RemoteFolderSurfaceModel = CurrentRemoteFolderSurfaceModel()
        Dim needRemote As Boolean = remoteModel.IsRemote AndAlso
                                    (remoteModel.CanGoUp OrElse remoteModel.ShowIncludeSubfoldersAction OrElse remoteModel.HasSubfolders)
        If surface Is Nothing OrElse (Not summary.HasAny AndAlso start = ViewerStartActions.None AndAlso Not needRemote) Then Return
        If Not empty_State_Surface_Hooked Then
            empty_State_Surface_Hooked = True
            AddHandler surface.SizeChanged, AddressOf EmptyStateSurfaceChanged
            AddHandler surface.BackColorChanged, AddressOf EmptyStateSurfaceChanged
        End If
        empty_State_Buttons.Ensure(
            surface,
            summary.HasHiddenDocuments,
            Function() BuildEmptyStateActionButton("btn_Empty_Include_Documents", AddressOf EmptyStateIncludeDocumentsClicked),
            summary.HasArchives,
            Function() BuildEmptyStateActionButton("btn_Empty_Open_Archive", AddressOf EmptyStateOpenArchiveClicked),
            start.HasFlag(ViewerStartActions.OpenFolder),
            Function() BuildEmptyStateActionButton("btn_Empty_Open_Folder", Sub(s, e) SelectFolderViaDialog()),
            start.HasFlag(ViewerStartActions.OtherComputerFiles),
            Function() BuildEmptyStateActionButton("btn_Empty_Other_Computer", AddressOf EmptyStateOtherComputerClicked))
        empty_State_Buttons.EnsureShortcutsLink(
            surface,
            start.HasFlag(ViewerStartActions.ShortcutsLink),
            AddressOf BuildEmptyStateShortcutsLink)
        empty_State_Buttons.EnsureRemote(
            surface,
            remoteModel.CanGoUp,
            Function() BuildEmptyStateActionButton("btn_Empty_Remote_Up", AddressOf EmptyStateRemoteUpClicked),
            remoteModel.ShowIncludeSubfoldersAction,
            Function() BuildEmptyStateActionButton("btn_Empty_Remote_Include_Subfolders", AddressOf EmptyStateRemoteIncludeSubfoldersClicked),
            remoteModel.HasSubfolders,
            Function() BuildRemoteSubfoldersPanel())
    End Sub

    Private Function BuildRemoteSubfoldersPanel() As FlowLayoutPanel
        Dim panel As New FlowLayoutPanel With {
            .Name = "pnl_Empty_Remote_Subfolders",
            .Visible = False,
            .AutoScroll = True,
            .WrapContents = True,
            .FlowDirection = FlowDirection.LeftToRight,
            .BorderStyle = BorderStyle.None,
            .Margin = New Padding(0),
            .AllowDrop = True}
        AdmitLowerIntegrityMessages(panel)
        AddHandler panel.HandleCreated, Sub(s, e) ApplyRemoteSubfoldersScrollTheme(panel, panel_Media, force:=True)
        AddHandler panel.Disposed, Sub(s, e) DisposeRemoteSubfolderGlyph()
        AddHandler panel.DragEnter, AddressOf Form1_DragEnter
        AddHandler panel.DragDrop, AddressOf Form1_DragDrop
        Return panel
    End Function

    Private Sub ApplyRemoteSubfoldersScrollTheme(panel As FlowLayoutPanel, surface As Panel, Optional force As Boolean = False)
        If panel Is Nothing OrElse panel.IsDisposed OrElse surface Is Nothing OrElse surface.IsDisposed Then Return
        Dim wantDark As Boolean = Not SystemInformation.HighContrast AndAlso ChromeTheme.RelativeLuminance(surface.BackColor) < 0.5R
        If Not force AndAlso remote_Subfolder_Scroll_Dark.HasValue AndAlso remote_Subfolder_Scroll_Dark.Value = wantDark Then Return
        If Not panel.IsHandleCreated Then Return
        ThemeApplier.ApplyNativeScrollBarTheme(panel, wantDark)
        remote_Subfolder_Scroll_Dark = wantDark
    End Sub

    Private Function EnsureRemoteSubfolderGlyph(designScale As Single, ink As Color, rtl As Boolean) As Bitmap
        Dim glyphPx As Integer = Math.Max(12, UiScale.Px(ButtonGlyphs.GlyphLogicalSize, designScale))
        Dim gapPx As Integer = Math.Max(4, UiScale.Px(ButtonGlyphs.GapLogicalSize, designScale))
        Dim key As String = glyphPx.ToString() & "|" & gapPx.ToString() & "|" & ink.ToArgb().ToString() & "|" & If(rtl, "1", "0")
        If remote_Subfolder_Glyph IsNot Nothing AndAlso String.Equals(remote_Subfolder_Glyph_Key, key, StringComparison.Ordinal) Then
            Return remote_Subfolder_Glyph
        End If
        For Each btn As Button In remote_Subfolder_Buttons
            If Not btn.IsDisposed Then btn.Image = Nothing
        Next
        DisposeRemoteSubfolderGlyph()
        Try
            Dim composed As New Bitmap(glyphPx + gapPx, glyphPx)
            Try
                composed.SetResolution(96.0F, 96.0F)
                Using glyph As Bitmap = GlyphRenderer.Render("content.folder", glyphPx, ink, AddressOf RuntimeBootstrap.OpenBundledAsset)
                    Using g As Graphics = Graphics.FromImage(composed)
                        g.Clear(Color.Transparent)
                        g.DrawImageUnscaled(glyph, If(rtl, gapPx, 0), 0)
                    End Using
                End Using
            Catch
                composed.Dispose()
                Throw
            End Try
            remote_Subfolder_Glyph = composed
            remote_Subfolder_Glyph_Key = key
        Catch
            remote_Subfolder_Glyph = Nothing
            remote_Subfolder_Glyph_Key = String.Empty
        End Try
        Return remote_Subfolder_Glyph
    End Function

    Private Sub DisposeRemoteSubfolderGlyph()
        Dim old As Bitmap = remote_Subfolder_Glyph
        remote_Subfolder_Glyph = Nothing
        remote_Subfolder_Glyph_Key = String.Empty
        old?.Dispose()
    End Sub

    Private Sub SyncRemoteSubfolderButtons(panel As FlowLayoutPanel,
                                           model As RemoteFolderSurfaceModel,
                                           surface As Panel,
                                           designScale As Single,
                                           tileWidth As Integer,
                                           tileHeight As Integer,
                                           buttonGap As Integer)
        Dim keyBuilder As New System.Text.StringBuilder(model.Breadcrumb)
        For Each item As RemoteFolderSurfaceItem In model.Subfolders
            keyBuilder.Append(ChrW(31)).Append(item.Name).Append(ChrW(30)).Append(item.FullPath)
        Next
        Dim key As String = keyBuilder.ToString()

        Dim ink As Color = ChromeTheme.ContrastingText(surface.BackColor)
        Dim btnBack As Color = ChromeTheme.Blend(surface.BackColor, ink, 0.08F)
        Dim btnBorder As Color = ChromeTheme.Blend(surface.BackColor, ink, 0.35F)
        Dim btnHover As Color = ChromeTheme.Blend(surface.BackColor, ink, 0.16F)
        Dim btnDown As Color = ChromeTheme.Blend(surface.BackColor, ink, 0.24F)
        Dim rtl As Boolean = Localization.IsRightToLeft()
        Dim flowDir As FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
        Dim tileFont As Font = If(script_Font IsNot Nothing, ScriptFontForDpi(panel.DeviceDpi), Nothing)
        Dim folderGlyph As Bitmap = EnsureRemoteSubfolderGlyph(designScale, ink, rtl)
        Dim tilePadding As New Padding(UiScale.Px(10, designScale), 0, UiScale.Px(8, designScale), 0)

        ApplyRemoteSubfoldersScrollTheme(panel, surface)
        panel.SuspendLayout()
        Try
            If Not String.Equals(remote_Subfolder_Tiles_Key, key, StringComparison.Ordinal) Then
                For Each existing As Button In remote_Subfolder_Buttons
                    existing.Image = Nothing
                    existing.Dispose()
                Next
                remote_Subfolder_Buttons.Clear()
                panel.Controls.Clear()

                For Each item As RemoteFolderSurfaceItem In model.Subfolders
                    Dim btn As New Button With {
                        .Tag = item.FullPath,
                        .Text = item.Name,
                        .AccessibleName = item.Name,
                        .AutoSize = False,
                        .AutoEllipsis = True,
                        .FlatStyle = FlatStyle.Flat,
                        .TabStop = True,
                        .AllowDrop = True,
                        .TextImageRelation = TextImageRelation.ImageBeforeText,
                        .ImageAlign = ContentAlignment.MiddleLeft,
                        .TextAlign = ContentAlignment.MiddleLeft,
                        .Padding = tilePadding,
                        .Image = folderGlyph}
                    AddHandler btn.Click, AddressOf EmptyStateRemoteSubfolderClicked
                    AdmitLowerIntegrityMessages(btn)
                    AddHandler btn.DragEnter, AddressOf Form1_DragEnter
                    AddHandler btn.DragDrop, AddressOf Form1_DragDrop
                    remote_Subfolder_Buttons.Add(btn)
                    panel.Controls.Add(btn)
                Next
                remote_Subfolder_Tiles_Key = key
            End If

            panel.BackColor = surface.BackColor
            panel.RightToLeft = If(rtl, RightToLeft.Yes, RightToLeft.No)
            panel.FlowDirection = flowDir
            panel.Padding = New Padding(buttonGap, buttonGap, 0, 0)
            Dim tileSize As New Size(Math.Max(1, tileWidth), Math.Max(1, tileHeight))
            Dim tileMargin As New Padding(0, 0, buttonGap, buttonGap)
            For Each btn As Button In remote_Subfolder_Buttons
                btn.Size = tileSize
                btn.Margin = tileMargin
                btn.Padding = tilePadding
                btn.BackColor = btnBack
                btn.ForeColor = ink
                btn.FlatAppearance.BorderColor = btnBorder
                btn.FlatAppearance.MouseOverBackColor = btnHover
                btn.FlatAppearance.MouseDownBackColor = btnDown
                btn.TextImageRelation = TextImageRelation.ImageBeforeText
                btn.ImageAlign = ContentAlignment.MiddleLeft
                btn.TextAlign = ContentAlignment.MiddleLeft
                btn.Image = folderGlyph
                btn.RightToLeft = If(rtl, RightToLeft.Yes, RightToLeft.No)
                If tileFont IsNot Nothing Then btn.Font = tileFont
            Next
        Finally
            panel.ResumeLayout(True)
        End Try
    End Sub

    Private Sub EmptyStateRemoteUpClicked(sender As Object, e As EventArgs)
        NavigateActiveResourceUp()
    End Sub

    Private Sub EmptyStateRemoteIncludeSubfoldersClicked(sender As Object, e As EventArgs)
        ToggleActiveResourceIncludeSubfolders()
    End Sub

    Private Sub EmptyStateRemoteSubfolderClicked(sender As Object, e As EventArgs)
        Dim targetPath As String = TryCast(TryCast(sender, Control)?.Tag, String)
        If String.IsNullOrEmpty(targetPath) Then Return
        NavigateActiveResourceSubfolder(targetPath)
    End Sub

    ''' <summary>Builds one action button. The caller stores it in its field BEFORE adding it to the surface: the surface's
    ''' ControlAdded handler recognises these buttons by field, and an unknown one restarts the layout without end.</summary>
    Private Function BuildEmptyStateActionButton(name As String, onClick As EventHandler) As Button
        Dim button As New Button With {
            .Name = name,
            .Visible = False,
            .TabStop = True,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Padding = New Padding(14, 0, 14, 0),
            .Margin = New Padding(0),
            .FlatStyle = FlatStyle.Flat,
            .AllowDrop = True}
        AddHandler button.Click, onClick
        AdmitLowerIntegrityMessages(button)
        AddHandler button.DragEnter, AddressOf Form1_DragEnter
        AddHandler button.DragDrop, AddressOf Form1_DragDrop
        Return button
    End Function

    Private Function BuildEmptyStateShortcutsLink() As LinkLabel
        Dim link As New LinkLabel With {
            .Name = "lnk_Empty_Shortcuts",
            .Visible = False,
            .TabStop = True,
            .AutoSize = True,
            .UseMnemonic = False,
            .LinkBehavior = LinkBehavior.AlwaysUnderline,
            .TextAlign = ContentAlignment.MiddleCenter,
            .Margin = New Padding(0),
            .AllowDrop = True}
        AddHandler link.LinkClicked, AddressOf EmptyStateShortcutsLinkClicked
        AdmitLowerIntegrityMessages(link)
        AddHandler link.DragEnter, AddressOf Form1_DragEnter
        AddHandler link.DragDrop, AddressOf Form1_DragDrop
        Return link
    End Function

    Private Sub EmptyStateShortcutsLinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs)
        ShowFirstRunHelp()
    End Sub

    Private Sub StyleEmptyStateShortcutsLink(link As LinkLabel, surface As Panel, designScale As Single, maxWidth As Integer)
        Dim caption As String = Localization.T("Сочетания клавиш, F1")
        Dim linkInk As Color = If(SystemInformation.HighContrast,
                                  SystemColors.HotTrack,
                                  ThemePalette.ReadableText(ThemeService.Palette.Link, surface.BackColor))
        Dim padX As Integer = UiScale.Px(8, designScale)
        Dim padY As Integer = UiScale.Px(6, designScale)
        link.Padding = New Padding(padX, padY, padX, padY)
        link.MinimumSize = New Size(0, UiScale.Px(32, designScale))
        link.BackColor = surface.BackColor
        link.ForeColor = linkInk
        link.LinkColor = linkInk
        link.ActiveLinkColor = ChromeTheme.ContrastingText(surface.BackColor)
        link.VisitedLinkColor = linkInk
        If script_Font IsNot Nothing Then link.Font = ScriptFontForDpi(link.DeviceDpi)
        link.Text = caption
        link.AccessibleName = caption
        link.RightToLeft = If(Localization.IsRightToLeft(), RightToLeft.Yes, RightToLeft.No)
        link.MaximumSize = New Size(Math.Max(1, maxWidth), 0)
    End Sub

    Private Sub HideEmptyStateActionButtons()
        empty_State_Buttons.HideAll()
    End Sub

    Private Sub EmptyStateSurfaceChanged(sender As Object, e As EventArgs)
        If remote_Folder_Loading_Active AndAlso remote_Folder_Loading_Shown Then
            If HasVisibleMediaOnSurface(panel_Media) Then
                PositionRemoteLoadingOverlay(panel_Media)
            Else
                PositionEmptyStateActions()
            End If
            If panel_Media IsNot Nothing Then panel_Media.Invalidate()
            Return
        End If
        If empty_State_Lines.Length = 0 Then Return
        PositionEmptyStateActions()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
    End Sub

    Private Sub EmptyStateIncludeDocumentsClicked(sender As Object, e As EventArgs)
        Dim prefs As ModernViewerPreferences = GetModernPreferences()
        If Not prefs.IncludeDocumentInNavigation Then
            prefs.IncludeDocumentInNavigation = True
        End If
        ApplyMediaKindNavigationPreferenceChange()
    End Sub

    Private Sub EmptyStateOpenArchiveClicked(sender As Object, e As EventArgs)
        OpenArchiveViaDialog()
    End Sub

    Private Function CanShowEmptyStateOnSurface(surface As Panel) As Boolean
        If surface Is Nothing OrElse empty_State_Lines.Length = 0 Then Return False
        For Each child As Control In surface.Controls
            If child.Visible AndAlso child IsNot welcome_Invite_Button AndAlso Not IsEmptyStateActionControl(child) Then
                Return False
            End If
        Next
        Return True
    End Function

    Private Function EmptyStateSurfaceArea(surface As Panel, designScale As Single) As Rectangle
        Dim margin As Integer = UiScale.Px(24, designScale)
        Dim area As Rectangle = Rectangle.Inflate(surface.ClientRectangle, -margin, -margin)
        If welcome_Invite_Button IsNot Nothing AndAlso welcome_Invite_Button.Visible Then
            area.Height = Math.Min(area.Height, welcome_Invite_Button.Top - UiScale.Px(12, designScale) - area.Top)
        End If
        Return area
    End Function

    Private Shared Function EmptyStateTextFlags() As TextFormatFlags
        Dim flags As TextFormatFlags = TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.HorizontalCenter
        If Localization.IsRightToLeft() Then flags = flags Or TextFormatFlags.RightToLeft
        Return flags
    End Function

    Private Function MeasureEmptyStateText(graphics As Graphics, areaWidth As Integer,
                                           titleFont As Font, hintFont As Font,
                                           flags As TextFormatFlags, lineGap As Integer,
                                           ByRef lineHeights As Integer()) As Integer
        Dim count As Integer = empty_State_Lines.Length
        lineHeights = New Integer(count - 1) {}
        Dim proposed As New Size(areaWidth, Integer.MaxValue)
        Dim total As Integer = 0
        For i As Integer = 0 To count - 1
            Dim text As String = empty_State_Lines(i)
            Dim font As Font = If(i = 0, titleFont, hintFont)
            Dim measured As Size
            If String.IsNullOrEmpty(text) Then
                measured = Size.Empty
            ElseIf graphics IsNot Nothing Then
                measured = TextRenderer.MeasureText(graphics, text, font, proposed, flags)
            Else
                measured = TextRenderer.MeasureText(text, font, proposed, flags)
            End If
            lineHeights(i) = measured.Height
            If measured.Height > 0 Then
                If total > 0 Then total += lineGap
                total += measured.Height
            End If
        Next
        Return total
    End Function

    Private Sub StyleEmptyStateButton(button As Button, surface As Panel, designScale As Single,
                                      maxWidth As Integer, caption As String)
        Dim target As Integer = UiScale.Px(44, designScale)
        button.MinimumSize = New Size(0, target)
        Dim ink As Color = ChromeTheme.ContrastingText(surface.BackColor)
        button.BackColor = ChromeTheme.Blend(surface.BackColor, ink, 0.08F)
        button.ForeColor = ink
        button.FlatAppearance.BorderColor = ChromeTheme.Blend(surface.BackColor, ink, 0.4F)
        button.FlatAppearance.MouseOverBackColor = ChromeTheme.Blend(surface.BackColor, ink, 0.16F)
        button.FlatAppearance.MouseDownBackColor = ChromeTheme.Blend(surface.BackColor, ink, 0.24F)
        If script_Font IsNot Nothing Then button.Font = ScriptFontForDpi(button.DeviceDpi)
        button.Text = caption
        button.AccessibleName = caption
        button.RightToLeft = If(Localization.IsRightToLeft(), RightToLeft.Yes, RightToLeft.No)
        button.MaximumSize = New Size(Math.Max(1, maxWidth), 0)
    End Sub

    Private Function ActiveEmptyStateButtons(summary As EmptyFolderHiddenSummary,
                                             remoteModel As RemoteFolderSurfaceModel) As List(Of Button)
        Dim buttons As New List(Of Button)(4)
        If remote_Folder_Loading_Active Then
            If remote_Folder_Loading_Shown AndAlso empty_State_Buttons.RemoteCancelButton IsNot Nothing Then
                buttons.Add(empty_State_Buttons.RemoteCancelButton)
            End If
            Return buttons
        End If
        Dim start As ViewerStartActions = CurrentStartActions()
        If start.HasFlag(ViewerStartActions.OpenFolder) AndAlso empty_State_Buttons.FolderButton IsNot Nothing Then buttons.Add(empty_State_Buttons.FolderButton)
        If start.HasFlag(ViewerStartActions.OtherComputerFiles) AndAlso empty_State_Buttons.ComputerButton IsNot Nothing Then buttons.Add(empty_State_Buttons.ComputerButton)
        If remoteModel.CanGoUp AndAlso empty_State_Buttons.RemoteUpButton IsNot Nothing Then buttons.Add(empty_State_Buttons.RemoteUpButton)
        If remoteModel.ShowIncludeSubfoldersAction AndAlso empty_State_Buttons.RemoteIncludeSubfoldersButton IsNot Nothing Then buttons.Add(empty_State_Buttons.RemoteIncludeSubfoldersButton)
        If summary.HasHiddenDocuments AndAlso empty_State_Buttons.DocsButton IsNot Nothing Then buttons.Add(empty_State_Buttons.DocsButton)
        If summary.HasArchives AndAlso empty_State_Buttons.ArchiveButton IsNot Nothing Then buttons.Add(empty_State_Buttons.ArchiveButton)
        Return buttons
    End Function

    ''' <summary>Shows, styles, and centres any active empty-state action buttons and remote subfolder tiles directly below the hint text.</summary>
    Friend Sub PositionEmptyStateActions()
        Dim surface As Panel = panel_Media
        If remote_Folder_Loading_Active Then
            If Me.IsDisposed OrElse Me.Disposing OrElse Not remote_Folder_Loading_Shown OrElse surface Is Nothing OrElse surface.IsDisposed Then
                HideEmptyStateActionButtons()
                Return
            End If
            If HasVisibleMediaOnSurface(surface) Then
                PositionRemoteLoadingOverlay(surface)
                Return
            End If
        End If
        If Me.IsDisposed OrElse Me.Disposing OrElse Not CanShowEmptyStateOnSurface(surface) Then
            HideEmptyStateActionButtons()
            Return
        End If
        Dim summary As EmptyFolderHiddenSummary = CurrentEmptyFolderHiddenSummary()
        Dim start As ViewerStartActions = CurrentStartActions()
        Dim remoteModel As RemoteFolderSurfaceModel = If(remote_Folder_Loading_Active, RemoteFolderSurfaceModel.None, CurrentRemoteFolderSurfaceModel())
        Dim needRemote As Boolean = remoteModel.IsRemote AndAlso
                                    (remoteModel.CanGoUp OrElse remoteModel.ShowIncludeSubfoldersAction OrElse remoteModel.HasSubfolders)
        If Not remote_Folder_Loading_Active AndAlso Not summary.HasAny AndAlso start = ViewerStartActions.None AndAlso Not needRemote Then
            HideEmptyStateActionButtons()
            Return
        End If
        EnsureEmptyStateActionButtons(summary)

        Dim designScale As Single = GetCurrentDpiScale()
        Dim area As Rectangle = EmptyStateSurfaceArea(surface, designScale)
        If area.Width <= 0 OrElse area.Height <= 0 Then
            HideEmptyStateActionButtons()
            Return
        End If

        Dim active As List(Of Button) = ActiveEmptyStateButtons(summary, remoteModel)
        If remote_Folder_Loading_Active Then
            If empty_State_Buttons.DocsButton IsNot Nothing Then empty_State_Buttons.DocsButton.Visible = False
            If empty_State_Buttons.ArchiveButton IsNot Nothing Then empty_State_Buttons.ArchiveButton.Visible = False
            If empty_State_Buttons.FolderButton IsNot Nothing Then empty_State_Buttons.FolderButton.Visible = False
            If empty_State_Buttons.ComputerButton IsNot Nothing Then empty_State_Buttons.ComputerButton.Visible = False
            If empty_State_Buttons.RemoteUpButton IsNot Nothing Then empty_State_Buttons.RemoteUpButton.Visible = False
            If empty_State_Buttons.RemoteIncludeSubfoldersButton IsNot Nothing Then empty_State_Buttons.RemoteIncludeSubfoldersButton.Visible = False
            If empty_State_Buttons.RemoteSubfoldersPanel IsNot Nothing Then empty_State_Buttons.RemoteSubfoldersPanel.Visible = False
            If empty_State_Buttons.ShortcutsLink IsNot Nothing Then empty_State_Buttons.ShortcutsLink.Visible = False
            If empty_State_Buttons.RemoteCancelButton IsNot Nothing Then
                StyleEmptyStateButton(empty_State_Buttons.RemoteCancelButton, surface, designScale, area.Width, Localization.T("Отмена"))
            End If
        Else
            If empty_State_Buttons.RemoteCancelButton IsNot Nothing Then empty_State_Buttons.RemoteCancelButton.Visible = False
            If empty_State_Buttons.DocsButton IsNot Nothing Then
                If summary.HasHiddenDocuments Then
                    StyleEmptyStateButton(empty_State_Buttons.DocsButton, surface, designScale, area.Width, Localization.T("Показывать документы"))
                Else
                    empty_State_Buttons.DocsButton.Visible = False
                End If
            End If
            If empty_State_Buttons.ArchiveButton IsNot Nothing Then
                If summary.HasArchives Then
                    StyleEmptyStateButton(empty_State_Buttons.ArchiveButton, surface, designScale, area.Width, Localization.T("Открыть архив.."))
                Else
                    empty_State_Buttons.ArchiveButton.Visible = False
                End If
            End If
            If empty_State_Buttons.FolderButton IsNot Nothing Then
                If start.HasFlag(ViewerStartActions.OpenFolder) Then
                    StyleEmptyStateButton(empty_State_Buttons.FolderButton, surface, designScale, area.Width, Localization.T("Открыть папку"))
                Else
                    empty_State_Buttons.FolderButton.Visible = False
                End If
            End If
            If empty_State_Buttons.ComputerButton IsNot Nothing Then
                If start.HasFlag(ViewerStartActions.OtherComputerFiles) Then
                    StyleEmptyStateButton(empty_State_Buttons.ComputerButton, surface, designScale, area.Width, Localization.T("Открыть файлы другого моего компьютера"))
                Else
                    empty_State_Buttons.ComputerButton.Visible = False
                End If
            End If
            If empty_State_Buttons.RemoteUpButton IsNot Nothing Then
                If remoteModel.CanGoUp Then
                    StyleEmptyStateButton(empty_State_Buttons.RemoteUpButton, surface, designScale, area.Width, Localization.T("Вверх"))
                Else
                    empty_State_Buttons.RemoteUpButton.Visible = False
                End If
            End If
            If empty_State_Buttons.RemoteIncludeSubfoldersButton IsNot Nothing Then
                If remoteModel.ShowIncludeSubfoldersAction Then
                    StyleEmptyStateButton(empty_State_Buttons.RemoteIncludeSubfoldersButton, surface, designScale, area.Width,
                                          RemoteFolderSurfaceRules.IncludeSubfoldersCaption(remoteModel.IncludedSubfolders))
                Else
                    empty_State_Buttons.RemoteIncludeSubfoldersButton.Visible = False
                End If
            End If
        End If

        Dim shortcutsLinkSize As Size = Size.Empty
        If empty_State_Buttons.ShortcutsLink IsNot Nothing Then
            If start.HasFlag(ViewerStartActions.ShortcutsLink) AndAlso Not remoteModel.HasSubfolders Then
                StyleEmptyStateShortcutsLink(empty_State_Buttons.ShortcutsLink, surface, designScale, area.Width)
                shortcutsLinkSize = empty_State_Buttons.ShortcutsLink.PreferredSize
            Else
                empty_State_Buttons.ShortcutsLink.Visible = False
            End If
        End If

        If active.Count = 0 AndAlso Not remoteModel.HasSubfolders AndAlso shortcutsLinkSize.IsEmpty Then
            If empty_State_Buttons.RemoteSubfoldersPanel IsNot Nothing Then empty_State_Buttons.RemoteSubfoldersPanel.Visible = False
            Return
        End If

        Dim sizes As New List(Of Size)(active.Count)
        For Each btn As Button In active
            sizes.Add(btn.PreferredSize)
        Next

        Dim family As String = If(Localization.FontFamily(), Font.FontFamily.Name)
        Dim flags As TextFormatFlags = EmptyStateTextFlags()
        Dim pointScale As Single = TextPointScale()
        Dim lineGap As Integer = UiScale.Px(10, designScale)
        Dim textToButtonsGap As Integer = UiScale.Px(16, designScale)
        Dim buttonGap As Integer = UiScale.Px(12, designScale)
        Dim buttonsToLinkGap As Integer = UiScale.Px(14, designScale)
        Dim textHeight As Integer = 0
        Using titleFont As New Font(family, 16.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point),
              hintFont As New Font(family, 11.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point)
            Dim heights As Integer() = Nothing
            If surface.IsHandleCreated Then
                Using g As Graphics = surface.CreateGraphics()
                    textHeight = MeasureEmptyStateText(g, area.Width, titleFont, hintFont, flags, lineGap, heights)
                End Using
            Else
                textHeight = MeasureEmptyStateText(Nothing, area.Width, titleFont, hintFont, flags, lineGap, heights)
            End If
        End Using

        If remoteModel.HasSubfolders Then
            If empty_State_Buttons.ShortcutsLink IsNot Nothing Then empty_State_Buttons.ShortcutsLink.Visible = False
            Dim remoteLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
                area,
                textHeight,
                sizes,
                remoteModel.Subfolders.Count,
                textToButtonsGap,
                textToButtonsGap,
                buttonGap,
                UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileMinWidth, designScale),
                UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileMaxWidth, designScale),
                UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileHeight, designScale),
                UiScale.Px(RemoteFolderSurfaceLayout.LogicalPanelMaxWidth, designScale),
                SystemInformation.VerticalScrollBarWidth,
                Localization.IsRightToLeft())
            For i As Integer = 0 To active.Count - 1
                Dim rect As Rectangle = remoteLayout.ActionButtonBounds(i)
                active(i).Location = rect.Location
                active(i).Visible = True
                active(i).BringToFront()
            Next
            If empty_State_Buttons.RemoteSubfoldersPanel IsNot Nothing Then
                Dim panel As FlowLayoutPanel = empty_State_Buttons.RemoteSubfoldersPanel
                panel.Bounds = remoteLayout.SubfolderPanelBounds
                SyncRemoteSubfolderButtons(panel, remoteModel, surface, designScale, remoteLayout.TileWidth, remoteLayout.TileHeight, buttonGap)
                panel.Visible = True
                panel.BringToFront()
            End If
        Else
            If empty_State_Buttons.RemoteSubfoldersPanel IsNot Nothing Then empty_State_Buttons.RemoteSubfoldersPanel.Visible = False
            Dim layout As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
                area, textHeight, sizes, textToButtonsGap, buttonGap, Localization.IsRightToLeft(),
                shortcutsLinkSize, buttonsToLinkGap)
            For i As Integer = 0 To active.Count - 1
                Dim rect As Rectangle = layout.ButtonBounds(i)
                active(i).Location = rect.Location
                active(i).Visible = True
                active(i).BringToFront()
            Next
            If empty_State_Buttons.ShortcutsLink IsNot Nothing AndAlso Not layout.FooterLinkBounds.IsEmpty Then
                empty_State_Buttons.ShortcutsLink.Location = layout.FooterLinkBounds.Location
                empty_State_Buttons.ShortcutsLink.Visible = True
                empty_State_Buttons.ShortcutsLink.BringToFront()
            End If
        End If
    End Sub

    ''' <summary>Paints the empty state on panel_Media - only while nothing is shown on it: a visible child (a
    ''' picture, the video) covers the panel anyway, and a stale flag must never write over a loading picture.</summary>
    Private Sub PaintEmptyState(sender As Object, e As PaintEventArgs)
        If remote_Folder_Loading_Active AndAlso (Not remote_Folder_Loading_Shown OrElse HasVisibleMediaOnSurface(panel_Media)) Then Return
        If Not CanShowEmptyStateOnSurface(panel_Media) Then Return
        ' Gaps are pixel lengths: l x (K x M), the viewer's own layout factor (L0361 rule S4 pixel form, L0363 A-D16).
        Dim designScale As Single = GetCurrentDpiScale()
        Dim area As Rectangle = EmptyStateSurfaceArea(panel_Media, designScale)
        If area.Width <= 0 OrElse area.Height <= 0 Then Return
        Dim ink As Color = ChromeTheme.ContrastingText(panel_Media.BackColor)
        Dim dim_Ink As Color = ChromeTheme.Blend(panel_Media.BackColor, ink, 0.7F)
        Dim family As String = If(Localization.FontFamily(), Font.FontFamily.Name)
        Dim flags As TextFormatFlags = EmptyStateTextFlags()
        ' Point fonts drawn and measured at this window's dpi: the nominal size takes M x D / S (L0361 rule S4,
        ' point form), never the bare nominal size, which reads through the system dpi (L0363 A-D5).
        Dim pointScale As Single = TextPointScale()
        Dim lineGap As Integer = UiScale.Px(10, designScale)
        Dim textToButtonsGap As Integer = UiScale.Px(16, designScale)
        Dim buttonGap As Integer = UiScale.Px(12, designScale)
        Dim buttonsToLinkGap As Integer = UiScale.Px(14, designScale)

        Dim visibleButtonSizes As New List(Of Size)(4)
        If remote_Folder_Loading_Active Then
            If empty_State_Buttons.RemoteCancelButton IsNot Nothing AndAlso empty_State_Buttons.RemoteCancelButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.RemoteCancelButton.Size)
            End If
        Else
            If empty_State_Buttons.FolderButton IsNot Nothing AndAlso empty_State_Buttons.FolderButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.FolderButton.Size)
            End If
            If empty_State_Buttons.ComputerButton IsNot Nothing AndAlso empty_State_Buttons.ComputerButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.ComputerButton.Size)
            End If
            If empty_State_Buttons.RemoteUpButton IsNot Nothing AndAlso empty_State_Buttons.RemoteUpButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.RemoteUpButton.Size)
            End If
            If empty_State_Buttons.RemoteIncludeSubfoldersButton IsNot Nothing AndAlso empty_State_Buttons.RemoteIncludeSubfoldersButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.RemoteIncludeSubfoldersButton.Size)
            End If
            If empty_State_Buttons.DocsButton IsNot Nothing AndAlso empty_State_Buttons.DocsButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.DocsButton.Size)
            End If
            If empty_State_Buttons.ArchiveButton IsNot Nothing AndAlso empty_State_Buttons.ArchiveButton.Visible Then
                visibleButtonSizes.Add(empty_State_Buttons.ArchiveButton.Size)
            End If
        End If
        Dim visibleLinkSize As Size = If(Not remote_Folder_Loading_Active AndAlso empty_State_Buttons.ShortcutsLink IsNot Nothing AndAlso empty_State_Buttons.ShortcutsLink.Visible,
                                         empty_State_Buttons.ShortcutsLink.Size,
                                         Size.Empty)

        Dim remoteModel As RemoteFolderSurfaceModel = If(remote_Folder_Loading_Active, RemoteFolderSurfaceModel.None, CurrentRemoteFolderSurfaceModel())
        Using titleFont As New Font(family, 16.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point),
              hintFont As New Font(family, 11.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point)
            Dim heights As Integer() = Nothing
            Dim textHeight As Integer = MeasureEmptyStateText(e.Graphics, area.Width, titleFont, hintFont, flags, lineGap, heights)
            Dim y As Integer
            If remoteModel.HasSubfolders AndAlso
               empty_State_Buttons.RemoteSubfoldersPanel IsNot Nothing AndAlso
               empty_State_Buttons.RemoteSubfoldersPanel.Visible Then
                Dim remoteLayout As RemoteFolderSurfaceLayout.Result = RemoteFolderSurfaceLayout.Arrange(
                    area,
                    textHeight,
                    visibleButtonSizes,
                    remoteModel.Subfolders.Count,
                    textToButtonsGap,
                    textToButtonsGap,
                    buttonGap,
                    UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileMinWidth, designScale),
                    UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileMaxWidth, designScale),
                    UiScale.Px(RemoteFolderSurfaceLayout.LogicalTileHeight, designScale),
                    UiScale.Px(RemoteFolderSurfaceLayout.LogicalPanelMaxWidth, designScale),
                    SystemInformation.VerticalScrollBarWidth,
                    Localization.IsRightToLeft())
                y = remoteLayout.TextTop
            Else
                Dim layout As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
                    area, textHeight, visibleButtonSizes, textToButtonsGap, buttonGap, Localization.IsRightToLeft(),
                    visibleLinkSize, buttonsToLinkGap)
                y = layout.TextTop
            End If
            For i As Integer = 0 To empty_State_Lines.Length - 1
                Dim text As String = empty_State_Lines(i)
                Dim h As Integer = heights(i)
                If String.IsNullOrEmpty(text) OrElse h <= 0 Then Continue For
                Dim font As Font = If(i = 0, titleFont, hintFont)
                Dim colour As Color = If(i = 0, ink, dim_Ink)
                TextRenderer.DrawText(e.Graphics, text, font, New Rectangle(area.Left, y, area.Width, h), colour, flags)
                y += h + lineGap
            Next
        End Using
    End Sub

#End If

End Class
