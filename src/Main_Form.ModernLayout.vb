Option Strict On

Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

' Modern responsive layout for Main_Form.
'
' The original UI hand-placed every toolbar control with absolute pixel math
' (see Main_Form.UILayout.vb history). This partial replaces that model:
'   * flow_Toolbar  (Panel,          Dock=Top)    - all chrome, two rows, each
'                                                    with a right-edge overflow
'                                                    menu (Main_Form.ToolbarOverflow.vb)
'   * panel_Status  (FlowLayoutPanel, Dock=Bottom) - status / current-file
'   * panel_Media   (Panel,          Dock=Fill)    - the media surface
'
' The existing Button/Label/ComboBox/CheckBox instances are reparented at
' runtime, so every "Handles ..." clause and the colour-scheme loop keep working
' unchanged. The media surface lives in panel_Media, so picture-box geometry is
' panel-relative (the old "lbl_Status.Bottom" top offset collapses to 0) and
' full-screen is just a matter of hiding the two chrome panels.
Partial Public Class Main_Form

    Friend WithEvents panel_Media As Panel
    ' Named flow_Toolbar for history, but since the overflow rework it is a plain
    ' Panel laid out by hand (see Main_Form.ToolbarOverflow.vb): two rows, each
    ' collapsing controls that don't fit into a right-edge "more" dropdown instead
    ' of wrapping onto extra rows (which used to push down over the image).
    Friend WithEvents flow_Toolbar As Panel
    Friend WithEvents panel_Status As FlowLayoutPanel

    Private modern_Layout_Built As Boolean = False

    ' --- Dark title bar (DWM) ---------------------------------------------
    <DllImport("dwmapi.dll", PreserveSig:=True)>
    Private Shared Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef attrValue As Integer, attrSize As Integer) As Integer
    End Function

    Private Const DWMWA_USE_IMMERSIVE_DARK_MODE As Integer = 20
    Private Const DWMWA_USE_IMMERSIVE_DARK_MODE_OLD As Integer = 19

    ''' <summary>
    ''' Reparents the existing Designer controls into docked container panels.
    ''' Safe to call once; further calls are ignored.
    ''' </summary>
    Friend Sub BuildModernLayout()
        If modern_Layout_Built Then Return
        modern_Layout_Built = True

        Me.SuspendLayout()

        panel_Media = New Panel With {
            .Name = "panel_Media",
            .Dock = DockStyle.Fill,
            .Margin = New Padding(0)
        }
        flow_Toolbar = New Panel With {
            .Name = "flow_Toolbar",
            .Dock = DockStyle.Top,
            .Padding = New Padding(2),
            .Margin = New Padding(0)
        }
        panel_Status = New FlowLayoutPanel With {
            .Name = "panel_Status",
            .Dock = DockStyle.Bottom,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .WrapContents = True,
            .Padding = New Padding(4, 1, 4, 1),
            .Margin = New Padding(0)
        }

        ' Media surface. In WinForms ControlCollection.Add appends to the end (backmost z-order),
        ' so index 0 is frontmost. Keep net48 unchanged; on modern, lbl_Help_Info sits at the back
        ' behind the picture/browser surfaces, and empty picture boxes start hidden until media loads.
#If NETFRAMEWORK Then
        ReparentInto(panel_Media, {CType(lbl_Help_Info, Control), Web_Browser, Picture_Box_2, Picture_Box_1})
#Else
        Picture_Box_1.Visible = is_PictureBox1_Visible
        Picture_Box_2.Visible = is_PictureBox2_Visible
        ReparentInto(panel_Media, {Picture_Box_1, Picture_Box_2, Web_Browser, CType(lbl_Help_Info, Control)})
#End If

        ' Toolbar, left-to-right reading order. The first four are the "priority"
        ' core that stays visible and lets the folder box shrink; everything after
        ' collapses into the right-edge overflow menu when it doesn't fit (see
        ' Main_Form.ToolbarOverflow.vb / LayoutToolbar).
        Dim toolbar_Order As Control() = {
            chkbox_Top_Most, cmbox_Sort, lbl_Folder, cmbox_Media_Folder,
            btn_choose_file, btn_Select_Folder, btn_Review, btn_Panel,
            btn_Full_Screen, lbl_Slideshow_Time, btn_Language, lbl_Info,
            btn_RecentFiles, lbl_File_Number, btn_Prev_File, btn_Next_File,
            btn_Next_Random, btn_Random_Slideshow, btn_Slideshow,
            btn_Move_Table, btn_Rename, bt_Delete, lbl_Zoom}
        ReparentInto(flow_Toolbar, toolbar_Order)

        ' Status line at the bottom.
        ReparentInto(panel_Status, {CType(lbl_Current_File, Control), lbl_Status})

        ' OCR + Translation toolbar button (created in code, not the Designer);
        ' added here so the styling/recolour passes below pick it up uniformly.
        BuildOcrToolbarControls(flow_Toolbar)

        ' "Translate in browser" companion button (doc-html-translate), right after
        ' the OCR button so it joins the overflow set and the uniform styling.
        BuildBrowserTranslateToolbarControls(flow_Toolbar)

#If Not NETFRAMEWORK Then
        ' Audio/subtitle track picker - collapsed out of the row unless the playing
        ' video actually offers a choice (O-ISO-7).
        BuildVideoTracksToolbarControls(flow_Toolbar)

        ' Image editor entry point - shown for a still image, by the same predicate and
        ' at the same recompute point as the translate buttons.
        BuildImageEditorToolbarControls(flow_Toolbar)

        ' "Replace with video" - the mirror image of the editor's predicate, shown only
        ' while an animation is actually playing.
        BuildToVideoToolbarControls(flow_Toolbar)

        ' The «Ресурс» button (ticket 118 Ф-2): created here so it joins the docked layout and
        ' the overflow set like every other carrier, and exists before BuildChromePanels.
        EnsureResourceButton()
        EnsureOpenUrlButton()
        RefreshResourceButton()
#End If

        ' Right-edge "more" button + the priority/overflow partitioning that
        ' LayoutToolbar() uses. Built after the OCR button so it is part of the
        ' overflow set. Must precede ApplyModernStyling so the button is styled
        ' with the rest of the chrome.
        BuildToolbarOverflow(flow_Toolbar)

        ' Add Fill first (back of z-order) so the docked strips reserve their
        ' space and the media panel takes the remainder.
        Me.Controls.Add(panel_Media)
        Me.Controls.Add(panel_Status)
        Me.Controls.Add(flow_Toolbar)

#If NETFRAMEWORK Then
        ApplyModernStyling()
#Else
        ' The docked strips are dead carriers here: the floating chrome rows and the
        ' floating status show in their place. An invisible DOCKED control still
        ' reserves its band, though - panel_Media was squeezed between flow_Toolbar's
        ' 60 px and the status strip's own height, and the zoomed picture left a dark
        ' frame of the media background around itself instead of filling the window
        ' (the owner's ruling: the content uses the whole surface, 2026-10-12).
        ' Zero the footprint: no band, no paint, no layout claim.
        flow_Toolbar.Visible = False
        panel_Status.Visible = False
        flow_Toolbar.Height = 0
        panel_Status.AutoSize = False
        panel_Status.Height = 0
#End If

        Me.ResumeLayout(True)

        ' First manual layout (also fixes the panel height to a single row).
        LayoutToolbar()
    End Sub

    Private Sub ReparentInto(target As Control, controls As Control())
        For Each c As Control In controls
            If c IsNot Nothing Then
                If c.Parent IsNot Nothing Then c.Parent.Controls.Remove(c)
                target.Controls.Add(c)
            End If
        Next
    End Sub

    ''' <summary>
    ''' Flat, modern styling for the chrome + clearer glyphs on the buttons that
    ''' used cryptic ASCII captions. Tooltips (set in InitializeTooltips) remain
    ''' the discoverability layer.
    ''' </summary>
#If NETFRAMEWORK Then
    Private Sub ApplyModernStyling()
        Dim ui_Font As New Font("Segoe UI", 9.0F, FontStyle.Regular)
        Dim glyph_Font As New Font("Segoe UI Symbol", 10.0F, FontStyle.Regular)

        ' Transparent so the toolbar can float over the full-screen image; in
        ' windowed mode it shows the form's themed background between buttons.
        flow_Toolbar.BackColor = Color.Transparent

        ' Folder combo gets room for paths; sort combo stays compact.
        cmbox_Media_Folder.Font = ui_Font
        cmbox_Media_Folder.Width = 320
        cmbox_Sort.Font = ui_Font
        cmbox_Sort.Width = 70

        ' One uniform row height so every button/combo lines up - no vertical
        ' "jumping" from glyph-vs-text font metrics. The floor is the ICON-RENDER 0.15
        ' rule 5 hit-target minimum: 28 logical px for a mouse- or pen-driven control.
        Dim row_H As Integer = Math.Max(cmbox_Media_Folder.PreferredHeight, 28)
        toolbar_Row_Height = row_H

        For Each c As Control In flow_Toolbar.Controls
            Dim b As Button = TryCast(c, Button)
            If b IsNot Nothing Then
#If Not NETFRAMEWORK Then
                ' "Replace with video" draws a private-use Segoe MDL2 codepoint: in Segoe UI
                ' it has no glyph and no fallback, so it rendered as a box (audit B-08).
                If b IsNot btn_ToVideo Then b.Font = ui_Font
#Else
                b.Font = ui_Font
#End If
                b.FlatStyle = FlatStyle.Flat
                b.FlatAppearance.BorderSize = 0
                b.UseVisualStyleBackColor = False
                b.TextAlign = ContentAlignment.MiddleCenter
                b.ImageAlign = ContentAlignment.MiddleCenter
                b.AutoSize = True
                b.AutoSizeMode = AutoSizeMode.GrowAndShrink
                ' Lock the height to row_H (width still auto-fits the caption).
                b.MinimumSize = New Size(0, row_H)
                b.MaximumSize = New Size(0, row_H)
                b.Margin = New Padding(2, 1, 2, 1)
            ElseIf TypeOf c Is ComboBox Then
                c.Font = ui_Font
                c.Margin = New Padding(2, 1, 2, 1)
            ElseIf TypeOf c Is Label Then
                c.Font = ui_Font
                ' Vertically centre the (shorter) label text within the row.
                c.Margin = New Padding(0, Math.Max(1, (row_H - c.PreferredSize.Height) \ 2), 4, 0)
            ElseIf TypeOf c Is CheckBox Then
                c.Font = ui_Font
                c.Margin = New Padding(2, 2, 6, 2)   ' always-on-top: pinned top-left
            End If
        Next

        ' The mainline reads the catalog SVG path data, rather than relying on a
        ' Unicode/MDL2 character whose drawing changes by font and Windows version.
        ' The x86 fallback keeps its Unicode captions (spec 027 section 3.3 exception).
#If NETFRAMEWORK Then
        ' Keep the exact legacy captions: the Designer strings are placeholders, not
        ' user-facing labels.  The x86 maintenance branch intentionally remains glyph-based.
        btn_Review.Text = "⟳"
        btn_Panel.Text = "▦"
        btn_Full_Screen.Text = "⛶"
        btn_Slideshow.Text = "▶▶"
        btn_Random_Slideshow.Text = "⤮▶"
        btn_Next_Random.Text = "⚄"
        btn_Rename.Text = "✎"
        btn_RecentFiles.Text = "▾"
        For Each gb As Button In New Button() {btn_Review, btn_Panel, btn_Full_Screen,
                                               btn_Slideshow, btn_Random_Slideshow,
                                               btn_Next_Random, btn_Rename, btn_RecentFiles,
                                               btn_Overflow, btn_Overflow_2}
            If gb IsNot Nothing Then gb.Font = glyph_Font
        Next
#Else
        ' This control is deliberately not in the current icon catalog.  Keep its
        ' established Unicode caption until proposal 2 of contract 027 lands.
        btn_Random_Slideshow.Text = "⤮▶"
        btn_Random_Slideshow.Font = glyph_Font
        ApplyCatalogToolbarGlyphs()
#End If

        For Each c As Control In panel_Status.Controls
            c.Font = ui_Font
            c.Margin = New Padding(6, 1, 6, 1)
        Next
    End Sub

#End If

    ''' <summary>
    ''' Full-screen overlay mode: hosts the toolbar inside panel_Media, floated
    ''' over the (full-screen) image with a see-through background. In windowed
    ''' mode the toolbar is docked at the top of the form instead.
    ''' </summary>
#If NETFRAMEWORK Then
    Friend Sub SetToolbarOverlay(overlay As Boolean)
        If flow_Toolbar Is Nothing OrElse panel_Media Is Nothing Then Return

        If overlay Then
            If flow_Toolbar.Parent IsNot panel_Media Then
                If flow_Toolbar.Parent IsNot Nothing Then flow_Toolbar.Parent.Controls.Remove(flow_Toolbar)
                flow_Toolbar.Dock = DockStyle.None
                flow_Toolbar.Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right
                panel_Media.Controls.Add(flow_Toolbar)
            End If
            flow_Toolbar.Location = Point.Empty
            flow_Toolbar.Width = panel_Media.ClientSize.Width
            flow_Toolbar.BringToFront()
        Else
            If flow_Toolbar.Parent IsNot Me Then
                If flow_Toolbar.Parent IsNot Nothing Then flow_Toolbar.Parent.Controls.Remove(flow_Toolbar)
                flow_Toolbar.Dock = DockStyle.Top
                Me.Controls.Add(flow_Toolbar)
                ' SendToBack, not BringToFront: WinForms docks from the highest z-index
                ' down, so the toolbar must dock before the Fill panel takes the rest.
                ' In front it docked last and covered the top of the image (audit B-02).
                flow_Toolbar.SendToBack()
            End If
        End If

        ApplyToolbarRegion(overlay)
    End Sub

    ''' <summary>
    ''' Clips the toolbar window to just the button/combo rectangles so the gaps
    ''' between them are genuinely cut out - the full-screen image shows straight
    ''' through (WinForms "transparent" backgrounds only reveal the parent's
    ''' fill, never a sibling control, so a Region with holes is the real fix).
    ''' Passing False removes the clip (windowed mode = normal solid bar).
    ''' </summary>
    Friend Sub ApplyToolbarRegion(useHoles As Boolean)
        If flow_Toolbar Is Nothing Then Return

        Dim previous As Region = flow_Toolbar.Region

        If Not useHoles Then
            If previous IsNot Nothing Then
                flow_Toolbar.Region = Nothing
                previous.Dispose()
            End If
            Return
        End If

        ' Lay the toolbar out at its current width first so child bounds are final.
        flow_Toolbar.PerformLayout()

        Dim holes As New Region()
        holes.MakeEmpty()
        For Each c As Control In flow_Toolbar.Controls
            If c.Visible Then
                Dim r As Rectangle = c.Bounds
                r.Inflate(1, 1)   ' 1px halo: avoids edge-clipping but keeps the gap see-through
                holes.Union(r)
            End If
        Next

        flow_Toolbar.Region = holes
        If previous IsNot Nothing Then previous.Dispose()
    End Sub

#End If

    ''' <summary>
    ''' Re-applies the active colour scheme to the chrome. Replaces the old
    ''' "For Each ctrl In Me.Controls" loop, recursing into the new container
    ''' panels so reparented controls are still recoloured.
    ''' </summary>
    Friend Sub RecolorChrome(back_Color As Color, opposite_Color As Color)
        If Not modern_Layout_Built Then Return
#If Not NETFRAMEWORK Then
        ' L0303 M-4 (b): the opt-in cost of this colour step (0 and no line unless FMS_UI_TIMING=1).
        Dim timingLayouts As Integer
        Dim timingStart As Long = PanelColourTiming.Begin(timingLayouts)
#End If

#If NETFRAMEWORK Then
        Dim effectiveOpposite As Color = If(IsDarkColor(back_Color), Color.White, opposite_Color)
        If Not IsDarkColor(back_Color) AndAlso Not IsDarkColor(effectiveOpposite) Then
            effectiveOpposite = Color.Black
        End If
#Else
        ' L0303 R-2: the floating panels take the sample unaltered and the panel colour model decides the
        ' ink; the hidden legacy carriers keep the scheme's own WCAG opposite (Utils.GetOppositeColor).
        Dim effectiveOpposite As Color = opposite_Color
#End If

        Dim hover_Color As Color = BlendColor(back_Color, effectiveOpposite, 0.18F)

        ' Toolbar stays transparent (floats over the image in full-screen and
        ' shows the form's themed background when docked); only the buttons are
        ' opaque. The status bar is an opaque bottom strip.
        flow_Toolbar.BackColor = Color.Transparent
        panel_Status.BackColor = back_Color

        RecolorContainer(flow_Toolbar, back_Color, effectiveOpposite, hover_Color)
        RecolorContainer(panel_Status, back_Color, effectiveOpposite, hover_Color)
#If Not NETFRAMEWORK Then

        ' The floating panels follow the picture the way this toolbar does.
        ChromeApplyScheme(back_Color, Form_Color_Scheme)
#End If

#If NETFRAMEWORK Then
        ' Overflow dropdowns match the chrome.
        For Each m As ContextMenuStrip In New ContextMenuStrip() {overflow_Menu, overflow_Menu_2}
            If m IsNot Nothing Then
                m.BackColor = back_Color
                m.ForeColor = opposite_Color
            End If
        Next
#Else
        ' The overflow dropdowns are menus, and menus follow the application theme (spec 060,
        ' APP-STYLE rule 5 amendment: a content-coloured window's menus are still themed) - they
        ' paint through ToolStripManager.Renderer, so nothing is set here. Painting them in the
        ' picture's colour made a white-background photo open a white menu in dark mode.
#End If

#If NETFRAMEWORK Then
        ApplyTitleBarTheme(IsDarkColor(back_Color))
#Else
        ApplyTitleBarTheme(ChromePanelToneIsDark())
        PanelColourTiming.Complete(timingStart, timingLayouts)
#End If
    End Sub

    Private Sub RecolorContainer(parent As Control, back_Color As Color, opposite_Color As Color, hover_Color As Color)
        For Each ctrl As Control In parent.Controls
            Dim b As Button = TryCast(ctrl, Button)
            If b IsNot Nothing Then
                b.ForeColor = opposite_Color
                b.BackColor = back_Color
                b.FlatAppearance.MouseOverBackColor = hover_Color
                b.FlatAppearance.MouseDownBackColor = BlendColor(back_Color, opposite_Color, 0.30F)
            ElseIf TypeOf ctrl Is Label Then
                ctrl.ForeColor = opposite_Color
                ctrl.BackColor = Color.Transparent
            ElseIf TypeOf ctrl Is ComboBox Then
                ctrl.ForeColor = opposite_Color
                ctrl.BackColor = back_Color
            ElseIf TypeOf ctrl Is CheckBox Then
                ctrl.ForeColor = opposite_Color
                ctrl.BackColor = back_Color
            End If

            If ctrl.Controls.Count > 0 Then
                RecolorContainer(ctrl, back_Color, opposite_Color, hover_Color)
            End If
        Next
    End Sub

    Private Shared Function BlendColor(a As Color, b As Color, t As Single) As Color
        Return Color.FromArgb(
            ClampByte(a.R + (b.R - a.R) * t),
            ClampByte(a.G + (b.G - a.G) * t),
            ClampByte(a.B + (b.B - a.B) * t))
    End Function

    ''' <summary>Rounds to an Integer and clamps to 0..255 so Color.FromArgb can
    ''' never throw and CInt can never overflow on a stray/NaN input.</summary>
    Private Shared Function ClampByte(value As Single) As Integer
        If Single.IsNaN(value) Then Return 0
        If value <= 0F Then Return 0
        If value >= 255F Then Return 255
        Return CInt(value)
    End Function

#If NETFRAMEWORK Then
    Private Shared Function IsDarkColor(c As Color) As Boolean
        ' Rec. 601 luma; < 140 is treated as a dark background (the x86 fallback's rule, L0303 section 4.4).
        Return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) < 140.0
    End Function
#End If

    ''' <summary>Switch the native title bar between dark and light.</summary>
    Friend Sub ApplyTitleBarTheme(useDark As Boolean)
        If Not Me.IsHandleCreated Then Return
        Dim flag As Integer = If(useDark, 1, 0)
        ' Win10 2004+ uses attribute 20; older 10 builds used 19. Try both.
        If DwmSetWindowAttribute(Me.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, flag, 4) <> 0 Then
            DwmSetWindowAttribute(Me.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, flag, 4)
        End If
    End Sub

End Class
