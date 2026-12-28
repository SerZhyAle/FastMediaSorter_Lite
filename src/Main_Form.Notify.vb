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
    Private empty_State_Docs_Button As Button
    Private empty_State_Archive_Button As Button
    Private empty_State_Surface_Hooked As Boolean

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
        If child Is Nothing Then Return False
        Return child Is empty_State_Docs_Button OrElse child Is empty_State_Archive_Button
    End Function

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
        empty_State_Lines = EmptyStateRules.Lines(summary)
        EnsureEmptyStateActionButtons(summary)
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
        UpdateWelcomeInvite()
        PositionEmptyStateActions()
    End Sub

    Private Sub HideEmptyState()
        HideEmptyStateActionButtons()
        If empty_State_Lines.Length = 0 Then Return
        empty_State_Lines = Array.Empty(Of String)()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
        UpdateWelcomeInvite()
    End Sub

    ''' <summary>Re-localizes the empty-state text and action buttons when the UI language changes.</summary>
    Friend Sub RefreshEmptyStateForLanguage()
        If empty_State_Lines.Length = 0 Then Return
        Dim summary As EmptyFolderHiddenSummary = CurrentEmptyFolderHiddenSummary()
        empty_State_Lines = EmptyStateRules.Lines(summary)
        EnsureEmptyStateActionButtons(summary)
        PositionEmptyStateActions()
        If panel_Media IsNot Nothing Then panel_Media.Invalidate()
    End Sub

    Private Sub EnsureEmptyStateActionButtons(summary As EmptyFolderHiddenSummary)
        Dim surface As Panel = panel_Media
        If surface Is Nothing OrElse Not summary.HasAny Then Return
        If Not empty_State_Surface_Hooked Then
            empty_State_Surface_Hooked = True
            AddHandler surface.SizeChanged, AddressOf EmptyStateSurfaceChanged
            AddHandler surface.BackColorChanged, AddressOf EmptyStateSurfaceChanged
        End If
        If summary.HasHiddenDocuments AndAlso empty_State_Docs_Button Is Nothing Then
            empty_State_Docs_Button = BuildEmptyStateActionButton(surface, "btn_Empty_Include_Documents", AddressOf EmptyStateIncludeDocumentsClicked)
        End If
        If summary.HasArchives AndAlso empty_State_Archive_Button Is Nothing Then
            empty_State_Archive_Button = BuildEmptyStateActionButton(surface, "btn_Empty_Open_Archive", AddressOf EmptyStateOpenArchiveClicked)
        End If
    End Sub

    Private Function BuildEmptyStateActionButton(surface As Panel, name As String, onClick As EventHandler) As Button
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
        surface.Controls.Add(button)
        Return button
    End Function

    Private Sub HideEmptyStateActionButtons()
        If empty_State_Docs_Button IsNot Nothing Then empty_State_Docs_Button.Visible = False
        If empty_State_Archive_Button IsNot Nothing Then empty_State_Archive_Button.Visible = False
    End Sub

    Private Sub EmptyStateSurfaceChanged(sender As Object, e As EventArgs)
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

    Private Function ActiveEmptyStateButtons(summary As EmptyFolderHiddenSummary) As List(Of Button)
        Dim buttons As New List(Of Button)(2)
        If summary.HasHiddenDocuments AndAlso empty_State_Docs_Button IsNot Nothing Then buttons.Add(empty_State_Docs_Button)
        If summary.HasArchives AndAlso empty_State_Archive_Button IsNot Nothing Then buttons.Add(empty_State_Archive_Button)
        Return buttons
    End Function

    ''' <summary>Shows, styles, and centres any active empty-state action buttons directly below the hint text.</summary>
    Friend Sub PositionEmptyStateActions()
        Dim surface As Panel = panel_Media
        If Me.IsDisposed OrElse Me.Disposing OrElse Not CanShowEmptyStateOnSurface(surface) Then
            HideEmptyStateActionButtons()
            Return
        End If
        Dim summary As EmptyFolderHiddenSummary = CurrentEmptyFolderHiddenSummary()
        If Not summary.HasAny Then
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

        Dim active As List(Of Button) = ActiveEmptyStateButtons(summary)
        If empty_State_Docs_Button IsNot Nothing Then
            If summary.HasHiddenDocuments Then
                StyleEmptyStateButton(empty_State_Docs_Button, surface, designScale, area.Width, Localization.T("Показывать документы"))
            Else
                empty_State_Docs_Button.Visible = False
            End If
        End If
        If empty_State_Archive_Button IsNot Nothing Then
            If summary.HasArchives Then
                StyleEmptyStateButton(empty_State_Archive_Button, surface, designScale, area.Width, Localization.T("Открыть архив.."))
            Else
                empty_State_Archive_Button.Visible = False
            End If
        End If

        If active.Count = 0 Then Return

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

        Dim layout As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
            area, textHeight, sizes, textToButtonsGap, buttonGap, Localization.IsRightToLeft())
        For i As Integer = 0 To active.Count - 1
            Dim rect As Rectangle = layout.ButtonBounds(i)
            active(i).Location = rect.Location
            active(i).Visible = True
            active(i).BringToFront()
        Next
    End Sub

    ''' <summary>Paints the empty state on panel_Media - only while nothing is shown on it: a visible child (a
    ''' picture, the video) covers the panel anyway, and a stale flag must never write over a loading picture.</summary>
    Private Sub PaintEmptyState(sender As Object, e As PaintEventArgs)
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

        Dim visibleButtonSizes As New List(Of Size)(2)
        If empty_State_Docs_Button IsNot Nothing AndAlso empty_State_Docs_Button.Visible Then
            visibleButtonSizes.Add(empty_State_Docs_Button.Size)
        End If
        If empty_State_Archive_Button IsNot Nothing AndAlso empty_State_Archive_Button.Visible Then
            visibleButtonSizes.Add(empty_State_Archive_Button.Size)
        End If

        Using titleFont As New Font(family, 16.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point),
              hintFont As New Font(family, 11.0F * pointScale, FontStyle.Regular, GraphicsUnit.Point)
            Dim heights As Integer() = Nothing
            Dim textHeight As Integer = MeasureEmptyStateText(e.Graphics, area.Width, titleFont, hintFont, flags, lineGap, heights)
            Dim layout As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
                area, textHeight, visibleButtonSizes, textToButtonsGap, buttonGap, Localization.IsRightToLeft())
            Dim y As Integer = layout.TextTop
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
