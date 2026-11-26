Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

Partial Public NotInheritable Class Share_Settings_Form
    ''' <summary>Each page's former fold groups (210, recarded by 238): one left-menu item
    ''' and one collapsible group card per entry, in page order. The card carries the fold
    ''' state the left menu used to own.</summary>
    Private ReadOnly _pageGroups As New Dictionary(Of String, List(Of SettingsNavGroup))(StringComparer.Ordinal)
    Private _wheelSafety As SettingsWheelSafety
    Private _aboutStart As Control
    Private _hostingSnapshot As WorkerResponse
    Private _exchangeSnapshot As ExchangeSnapshot
    Private _fittingSettings As Boolean
    Private ReadOnly _fittedSettingsWidths As New Dictionary(Of Panel, Integer)()
    Private _heldSettingsControls As Control()

    ''' <summary>One former fold group of one page (238): its id in stored state, its
    ''' localized caption source, the collapsible card that frames its rows in the right
    ''' pane, and the rows themselves (210 section 5).</summary>
    Friend NotInheritable Class SettingsNavGroup
        Friend Id As String
        Friend CaptionSource As Func(Of String)
        Friend Card As SettingsGroupCard
        Friend Rows As New List(Of Control)()

        Friend ReadOnly Property Caption As String
            Get
                Return CaptionSource()
            End Get
        End Property

        ''' <summary>The card is the single fold state; before it exists (mid-build) the
        ''' group reads expanded, the build default of a page's first card.</summary>
        Friend Property Expanded As Boolean
            Get
                Return If(Card Is Nothing, True, Card.Expanded)
            End Get
            Set(value As Boolean)
                If Card IsNot Nothing Then Card.Expanded = value
            End Set
        End Property
    End Class

    Private Shared Function CreateSettingsSection(key As String, title As String) As CollapsibleSection
        Dim section As New CollapsibleSection(key, title)
        section.SuspendLayout()
        section.Body.SuspendLayout()
        Return section
    End Function

    Private Shared Iterator Function Descendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each nested In Descendants(child)
                Yield nested
            Next
        Next
    End Function

    ''' <summary>The block's own editor a subordinate-item click or a search reveal focuses
    ''' (210 section 4.4): its first selectable control in display order, a setting row
    ''' answering with its editor rather than its caption.</summary>
    Private Shared Function FirstSettingsBlockEditor(group As SettingsNavGroup) As Control
        For Each row As Control In group.Rows
            Dim owned = TryCast(row, ManagerSettingRow)
            If owned IsNot Nothing Then
                If owned.Editor.CanSelect Then Return owned.Editor
                Continue For
            End If
            For Each control In (New Control() {row}).Concat(Descendants(row))
                Dim inner = TryCast(control, ManagerSettingRow)
                Dim candidate = If(inner IsNot Nothing, inner.Editor, control)
                If candidate.CanSelect Then Return candidate
            Next
        Next
        Return Nothing
    End Function

    Private Shared Function SettingsPageCaption(section As CollapsibleSection) As String
        Return LocationLine.PageCaption(section.Key)
    End Function

    ''' <summary>The title of a page and the page name in a search hit. A page of the SFTP sharing component names the component
    ''' ("SFTP sharing: Network"), so a port, a service or a stop action is never read as the exchange server's (253 R-3); the
    ''' rail row keeps the short caption because the rail heading above it carries the component.</summary>
    Private Shared Function SettingsPageTitle(section As CollapsibleSection) As String
        Dim caption As String = SettingsPageCaption(section)
        Return If(SettingsRoutes.IsSftpPage(section.Key), Localization.TF("{0}: {1}", Localization.T("Общий доступ SFTP"), caption), caption)
    End Function

    ' The About group of the "help" page (BuildAboutRows and its rows) lives in Share_Settings_Form.About.vb.

    ''' <summary>The id of every page's "Advanced" group (FMSWIN-0378): the page's last card, folded on first use, holding the rows
    ''' that matter only when the defaults fail. The rows keep their captions, editors, storage and handlers.</summary>
    Friend Const AdvancedGroupId As String = "advanced"

    ''' <summary>The group ids an older build stored or linked to whose rows sit in the page's "Advanced" group now: a stored
    ''' selection, a fold anchor or a deep link that names one of them lands on that group.</summary>
    Private Shared ReadOnly RetiredAdvancedGroups As New Dictionary(Of String, String())(StringComparer.Ordinal) From {
        {"network", {"connections"}},
        {"hosting", {"service"}},
        {"exchange", {"configuration", "remote-admin", "service"}},
        {"drive", {"queue"}}}

    ''' <summary>The group a requested or stored id names today: a retired id whose rows moved to "Advanced" answers with that
    ''' group, every other id with itself.</summary>
    Friend Shared Function CurrentSettingsGroupId(pageId As String, groupId As String) As String
        If String.IsNullOrEmpty(pageId) OrElse String.IsNullOrEmpty(groupId) Then Return groupId
        Dim retired As String() = Nothing
        If RetiredAdvancedGroups.TryGetValue(pageId, retired) AndAlso Array.IndexOf(retired, groupId) >= 0 Then Return AdvancedGroupId
        Return groupId
    End Function

    ''' <summary>Whether a row of a page belongs to its "Advanced" group (FMSWIN-0378 table 3.2): ports and connection limits,
    ''' service management, the per-device table of the exchange account, the Drive queue and this PC's channel name, the
    ''' cursor of a broadcast, the welcome replay, and the exchange server's network, remote administration, service and
    ''' password-retention blocks. Each row moves with its caption, explanations, companion controls and feedback.</summary>
    Private Function IsAdvancedSettingsRow(pageKey As String, row As Control, rows As Control()) As Boolean
        Dim at As Integer = Array.IndexOf(rows, row)
        Select Case pageKey
            Case "startup"
                Return row.Name = "managerWelcomeReplay"
            Case "network"
                ' Everything before the LAN-only policy: the connection limit, the port, its Apply row and its warnings.
                Return chkLanOnly IsNot Nothing AndAlso at < Array.IndexOf(rows, PlacedControl(chkLanOnly))
            Case "hosting"
                ' From the switch to the service on: the service management, its explanations and feedback, the log actions.
                Return _btnSwitchToService IsNot Nothing AndAlso at >= Array.IndexOf(rows, DirectCast(_btnSwitchToService, Control))
            Case "exchange"
                If row Is _pnlXConfig OrElse row Is _pnlXPasswords OrElse (_pnlXRemoteAdmin IsNot Nothing AndAlso row Is _pnlXRemoteAdmin) Then Return True
                ' The listen port block: its heading up to the panel of the public address, the port range and the certificate.
                If _lblXNetworkTitle IsNot Nothing AndAlso at >= Array.IndexOf(rows, DirectCast(_lblXNetworkTitle, Control)) AndAlso
                   at < Array.IndexOf(rows, DirectCast(_pnlXConfig, Control)) Then Return True
                ' The firewall and the service, the trust link and the result line under them.
                Return _lblXServiceTitle IsNot Nothing AndAlso at >= Array.IndexOf(rows, DirectCast(_lblXServiceTitle, Control))
            Case "exchange-account"
                Return row Is _accDevicesTitle OrElse row Is _accDevices OrElse row Is _accGrip OrElse row Is _accRevokeRow OrElse row Is _accDevicesResult
            Case "drive"
                Return IsDriveQueueRow(row) OrElse Object.ReferenceEquals(row, _drvDevice)
            Case Live_Broadcast_Form.SettingsPageId
                Return _chkLiveCursor IsNot Nothing AndAlso row Is PlacedControl(_chkLiveCursor)
        End Select
        Return False
    End Function

    ' The page owns the old section's editors; each inner group is one collapsible card
    ' (238 section 2.3): header bar, hairline boundary, fold state of its own. The left
    ' menu names the blocks; the cards give them their bodies and their borders.
    Private Sub BuildContractGroups(section As CollapsibleSection)
        ' Group classification uses the original controls, before adjacent commands are packed.
        Dim commandRows = section.Body.Controls.OfType(Of FlowLayoutPanel)().
            Where(Function(flow) Object.Equals(flow.Tag, "sectionCommands")).ToArray()
        Dim rows = section.Body.Controls.Cast(Of Control)().
            SelectMany(Function(control) If(commandRows.Contains(TryCast(control, FlowLayoutPanel)),
                control.Controls.Cast(Of Control)(), {control}.AsEnumerable())).ToArray()
        ' FMSWIN-0378: the everyday rows keep their groups and their order; the "Advanced" rows follow as the page's last group.
        Dim advanced = rows.Where(Function(row) IsAdvancedSettingsRow(section.Key, row, rows)).ToArray()
        Dim ordered = rows.Where(Function(row) Not advanced.Contains(row)).Concat(advanced).ToArray()
        Dim groups As New List(Of SettingsNavGroup)()
        section.Body.SuspendLayout()
        section.Body.Controls.Clear()
        DirectCast(section.Body, TableLayoutPanel).RowStyles.Clear()
        DirectCast(section.Body, TableLayoutPanel).RowCount = 0
        Dim current As SettingsNavGroup = Nothing
        Dim groupId As String = Nothing
        For Each row In ordered
            Dim nextId = "basic"
            Dim caption As Func(Of String) = Function() section.Title
            ' An "Advanced" row answers for its own group whatever the page; the others are classified by their page.
            Select Case If(advanced.Contains(row), AdvancedGroupId, section.Key)
                Case AdvancedGroupId
                    nextId = AdvancedGroupId
                    caption = Function() Localization.T("Дополнительно")
                Case "startup"
                    Dim appearance = row.Contains(cmbTheme) OrElse row.Contains(cmbLanguage)
                    nextId = If(appearance, "appearance", "startup")
                    caption = If(appearance, Function() Localization.T("Тема и язык"), Function() Localization.T("Автозапуск и запуск"))
                Case "network"
                    ' The rows before the LAN-only policy are the page's "Advanced" group.
                    nextId = "access"
                    caption = Function() Localization.T("Сетевая политика и Wi-Fi")
                Case "hosting"
                    ' The service management is the page's "Advanced" group.
                    nextId = "status"
                    caption = Function() Localization.T("Текущее состояние")
                Case "exchange"
                    If row Is _pnlXAccounts Then
                        nextId = "accounts" : caption = Function() ExchangeAdminText.AccountsTitle()
                    ElseIf row Is _pnlXDevices Then
                        nextId = "devices" : caption = Function() Localization.T("Подключённые устройства")
                    ElseIf row Is _pnlXInvitations Then
                        nextId = "invitations" : caption = Function() Localization.T("Приглашения и регистрация")
                    ElseIf current IsNot Nothing Then
                        ' A row after a panel stays in that panel's card: a page never holds two cards of one id.
                        nextId = groupId : caption = current.CaptionSource
                    Else
                        nextId = "server" : caption = Function() Localization.T("Основные параметры")
                    End If
                Case "exchange-account"
                    Dim isClipboard = _clipRows.Contains(row)
                    ' FMSWIN-0387 P4: the two External control rows are a group of their own, titled by the shared words (D5)
                    Dim isExternal = _extRows.Contains(row)
                    nextId = If(row Is _pxGroup, "publishing", If(isClipboard, "clipboard", If(isExternal, "external-control", "account")))
                    caption = If(row Is _pxGroup, Function() ExchangePublishText.GroupTitle(),
                        If(isClipboard, Function() Localization.T("Буфер на сервере"),
                            If(isExternal, Function() ExternalControlWords.Text(ExternalControlKeys.Name), Function() Localization.T("Основные параметры"))))
                Case "remote-exchange"
                    ' One group per card of the remote administration window, in card order (5.6).
                    nextId = RemoteRailId(row)
                    caption = RemoteRailCaptionSource(row)
                Case "drive"
                    ' The sign-in and its commands, then what the app can see; the queue and this PC's channel name are "Advanced".
                    Dim onDevice = IsDriveDeviceRow(row)
                    nextId = If(onDevice, "device", "account")
                    caption = If(onDevice, Function() DriveChannelText.DeviceGroupTitle(), Function() DriveChannelText.AccountGroupTitle())
                Case "scheduled"
                    ' The page is one invocation block (L0352): the sentence, the state line and the
                    ' open-window link land in the same group.
                    nextId = "operations"
                    caption = Function() Localization.T("Операции")
                Case Live_Broadcast_Form.SettingsPageId
                    ' The viewers' preference and the note of a refused change are one block (L0332); the cursor is "Advanced".
                    nextId = "options"
                    caption = Function() Localization.T("Основные параметры")
                Case "help"
                    Dim about = Array.IndexOf(rows, row) >= Array.IndexOf(rows, _aboutStart)
                    nextId = If(about, "about", "documentation")
                    caption = If(about, Function() Localization.T("О программе"), Function() Localization.T("Документация"))
            End Select
            If current Is Nothing OrElse nextId <> groupId Then
                groupId = nextId
                current = New SettingsNavGroup With {.Id = groupId, .CaptionSource = caption}
                ' 238 section 2.2: the refined captions above never repeat the page title,
                ' and the card - not a bare label - marks where one block ends and the next
                ' begins. The page's first card is the one that starts open (T-3).
                Dim card As New SettingsGroupCard(current.Caption, groups.Count = 0) With {
                    .Name = "managerSettingsCard_" & section.Key & "_" & groupId}
                current.Card = card
                Dim pId = section.Key
                Dim grp = current
                AddHandler card.ExpandedChanged, Sub() OnGroupCardExpansionChanged(pId, grp)
                section.AddBodyRow(card)
                groups.Add(current)
            End If
            If row Is _clipTitle Then
                _clipTitle.Visible = False
                Continue For
            End If
            current.Rows.Add(row)
            current.Card.AddBodyRow(row)
        Next
        _pageGroups.Add(section.Key, groups)
        For Each commands In commandRows
            commands.Dispose()
        Next
        section.Body.ResumeLayout(False)
    End Sub

    Friend Sub SetGroupExpanded(pageId As String, group As SettingsNavGroup, expanded As Boolean)
        group.Expanded = expanded
    End Sub

    ''' <summary>The one fold-state write (238 T-4): the card raises the event after its own
    ''' single layout pass, the state is recorded at once, and the shown page is measured one
    ''' more time so the viewport's scrollbar follows the fold. A restore during the build
    ''' only records - no page is visible to re-measure.</summary>
    Private Sub OnGroupCardExpansionChanged(pageId As String, group As SettingsNavGroup)
        managerSettingsContext.Page(pageId).Groups(group.Id) = group.Card.Expanded
        If Not _built OrElse _loading Then Return
        Dim viewport As Panel = Nothing
        If _pages.TryGetValue(pageId, viewport) AndAlso viewport.Visible Then viewport.PerformLayout()
    End Sub

    ' Async state snapshots change many visibility/text values together, never one live layout per field.
    Private Function HoldSettingsPage(id As String) As IDisposable
        Dim page As Panel = Nothing
        If Not _built OrElse Not _pages.TryGetValue(id, page) Then Return Nothing
        Return New SettingsPageLayoutScope(page)
    End Function

    Private NotInheritable Class SettingsPageLayoutScope
        Implements IDisposable
        Private ReadOnly page As Panel
        Private ReadOnly held As Control()
        Friend Sub New(page As Panel)
            Me.page = page
            held = Descendants(page).ToArray()
            page.SuspendLayout()
            For Each control In held
                control.SuspendLayout()
            Next
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            For Each control In held.Reverse()
                control.ResumeLayout(True)
            Next
            page.ResumeLayout(True)
        End Sub
    End Class

    Private Sub HoldSettingsLayout()
        _heldSettingsControls = Descendants(Me).ToArray()
        For Each control In _heldSettingsControls
            control.SuspendLayout()
        Next
    End Sub

    Private Sub ReleaseSettingsLayout()
        For Each section In SettingsSections()
            section.Body.ResumeLayout(False)
            section.ResumeLayout(False)
        Next
        ' The cards were created suspended (their constructor's handoff, like the sections').
        For Each grp As SettingsNavGroup In _pageGroups.Values.SelectMany(Function(g) g)
            grp.Card.Body.ResumeLayout(False)
            grp.Card.ResumeLayout(False)
        Next
        For Each control In _heldSettingsControls.Reverse()
            control.ResumeLayout(False)
        Next
        _heldSettingsControls = Nothing
    End Sub

    Private Sub ConfigureSettingsContract()
        For Each field In GetType(Share_Settings_Form).GetFields(Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic)
            If Not GetType(Control).IsAssignableFrom(field.FieldType) Then Continue For
            Dim control = TryCast(field.GetValue(Me), Control)
            If control IsNot Nothing AndAlso control.Name.Length = 0 Then control.Name = field.Name
        Next
        If cmbLanguage IsNot Nothing Then toolTip.SetToolTip(cmbLanguage, Localization.T("Меняет язык всех открытых окон и меню сразу."))
        For Each row In Descendants(Me).OfType(Of ManagerSettingRow)()
            Dim hint = toolTip.GetToolTip(row.Editor)
            If row.Editor Is numPort Then hint = Localization.T("Порт подключения. Изменение применяется отдельной кнопкой; обновите правило роутера и выданные коды.")
            If row.Editor Is numXPort Then hint = ExchangeText.PortNote()
            If hint.Length > 0 Then row.SetHint(hint)
        Next
        NormalizeSettingsControls(Me)
        _wheelSafety = New SettingsWheelSafety(Me)
        Application.AddMessageFilter(_wheelSafety)
        AddHandler Disposed, Sub() Application.RemoveMessageFilter(_wheelSafety)
        AddHandler UiLanguage.Changed, AddressOf RefreshSettingsLanguage
        AddHandler Disposed, Sub() RemoveHandler UiLanguage.Changed, AddressOf RefreshSettingsLanguage
    End Sub

    ' --- the boolean option rows of the pages (BOOLEAN-OPTION 2.0 sections 2 and 3, ticket 243 T-11c-b2b) -----------------
    ' Every check box of a page is made by `OptionRows.InFlow(check, OptionHint(check, text))` where it is created and the ROW
    ' goes where the check box went: the check stays a real child inside it (name, handlers, Checked, Tab order, persistence
    ' unchanged), the row is what the layout, Visible and Enabled see, and OptionRows.ArrangeAll(Me) lays it out once the
    ' window has its scale (OnLoad, a page shown, a language switch).

    ''' <summary>Where a caption starts inside a row (96-dpi px): the edge inset, the box and the gap. A note that belongs to a
    ''' row but stands under it (a state line that changes at run time) takes this as the margin of its reading-start side.</summary>
    Private Const CaptionInsetLogical As Integer = OptionRows.FlowEdgeInsetLogical + SettingsCheckBox.BoxSideLogical + SettingsCheckBox.CaptionGapLogical

    ''' <summary>The explanation that stands under a check box's caption inside its row: the page note this window used to put
    ''' in a table row of its own under the check box. Named after the check box (<c>Name &amp; "Hint"</c>), which is how
    ''' the window contract finds it. Nothing for an empty text (a check box with no explanation).</summary>
    Private Shared Function OptionHint(check As CheckBox, text As String) As Label
        If text.Length = 0 Then Return Nothing
        Return New Label With {.Name = check.Name & "Hint", .Text = text, .ForeColor = ThemeService.Palette.TextMuted}
    End Function

    ''' <summary>A row that stands in a top-down flow, where no cell hands it a width: it takes the content width the flow's
    ''' notes use and <see cref="FitSettingsContent"/> keeps it at that width or the page's, whichever is narrower.</summary>
    Private Shared Function FlowRow(row As OptionRowHost, contentWidth As Integer) As OptionRowHost
        row.Dock = DockStyle.None
        row.Anchor = AnchorStyles.Top Or AnchorStyles.Left
        row.Width = contentWidth
        row.Tag = contentWidth
        Return row
    End Function

    ''' <summary>What a page places for a check box: its row (a row is what stands in the table), else the check box itself.</summary>
    Private Shared Function PlacedControl(check As CheckBox) As Control
        Dim row As Control = OptionRows.RowOf(check)
        If row Is Nothing Then Return check
        Return row
    End Function

    ''' <summary>Shows or hides a check box THROUGH ITS ROW: the row is what a table or a flow reserves room for, so hiding only
    ''' the check box would leave the caption standing.</summary>
    Private Shared Sub SetBooleanVisible(check As CheckBox, visible As Boolean)
        PlacedControl(check).Visible = visible
    End Sub

    ''' <summary>Enables or disables a check box THROUGH ITS ROW, so the caption and the explanation dim with the box.</summary>
    Private Shared Sub SetBooleanEnabled(check As CheckBox, enabled As Boolean)
        PlacedControl(check).Enabled = enabled
    End Sub

    ''' <summary>Gives the caption the tooltip of its check box: the caption is the larger part of the target, and a tooltip
    ''' that appears over the box only would be missing over the words.</summary>
    Private Sub MirrorToolTip(check As CheckBox)
        Dim row = OptionRows.RowOf(check)
        If row Is Nothing Then Return
        Dim tip = toolTip.GetToolTip(check)
        If tip.Length > 0 Then toolTip.SetToolTip(row.Caption, tip)
    End Sub

    Private Sub NormalizeSettingsControls(parent As Control)
        For Each control In Descendants(parent).ToArray()
            Dim number = TryCast(control, NumericUpDown)
            If number IsNot Nothing Then
                Dim digitFont As New Font(Font.FontFamily, 12.0F)
                number.Font = digitFont
                AddHandler number.Disposed, Sub() digitFont.Dispose()
                number.Width = 110
            End If
            Dim button = TryCast(control, Button)
            If button IsNot Nothing AndAlso Not _navButtons.Values.Contains(button) AndAlso
               Not _headerCommands.Contains(button) AndAlso Not TypeOf button Is SettingsNavItemButton Then
                button.MinimumSize = New Size(0, 44)
                button.Padding = New Padding(16, 5, 16, 5)
                button.AutoSize = True
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink
                button.Dock = DockStyle.None
                button.Anchor = AnchorStyles.Top Or AnchorStyles.Left
            End If
            Dim check = TryCast(control, CheckBox)
            ' A check box inside its option row is the row's 32 px hit target; the row owns the height.
            If check IsNot Nothing AndAlso OptionRows.RowOf(check) Is Nothing Then
                check.MinimumSize = New Size(0, 44)
            End If
            ' Protocol addresses, ports and fingerprints keep their data direction in RTL.
            If TypeOf control Is TextBox OrElse TypeOf control Is NumericUpDown Then control.RightToLeft = RightToLeft.No
        Next
        FitSettingsContent()
    End Sub

    Private Shared Function HasSettingRowAncestor(control As Control) As Boolean
        Dim parent = control.Parent
        While parent IsNot Nothing
            ' An option row sizes its own caption, explanation and box (OptionRowHost.Arrange); the page fit leaves them alone.
            If TypeOf parent Is ManagerSettingRow OrElse TypeOf parent Is OptionRowHost Then Return True
            parent = parent.Parent
        End While
        Return False
    End Function

    Private Sub FitSettingsContent(Optional changedViewport As Panel = Nothing)
        If _fittingSettings OrElse _pages.Count = 0 Then Return
        _fittingSettings = True
        Try
            For Each viewport In _pages.Values
                If changedViewport IsNot Nothing AndAlso viewport IsNot changedViewport Then Continue For
                ' Reserve the scrollbar even while hidden, so disclosure does not refit the whole subtree twice.
                ' ClientSize already excludes it when visible; content/group padding is subtracted below.
                Dim width = Math.Max(1, viewport.ClientSize.Width - viewport.Padding.Horizontal -
                    If(viewport.VerticalScroll.Visible, 0, UiSizing.VerticalScrollBarWidthForDpi(DeviceDpi)))
                Dim previousWidth As Integer
                If _fittedSettingsWidths.TryGetValue(viewport, previousWidth) AndAlso previousWidth = width Then Continue For
                _fittedSettingsWidths(viewport) = width
                Dim controls = Descendants(viewport).ToArray()
                viewport.SuspendLayout()
                For Each child In controls
                    child.SuspendLayout()
                Next
                Try
                    For Each control In controls
                        If HasSettingRowAncestor(control) Then Continue For
                        Dim available = width
                        Dim ancestor = control.Parent
                        While ancestor IsNot Nothing AndAlso ancestor IsNot viewport
                            available -= ancestor.Padding.Horizontal + ancestor.Margin.Horizontal
                            ancestor = ancestor.Parent
                        End While
                        available = Math.Max(1, available - control.Margin.Horizontal)
                        Dim label = TryCast(control, Label)
                        If label IsNot Nothing AndAlso Not HasSettingRowAncestor(label) Then
                            label.MaximumSize = New Size(available, 0)
                        End If
                        Dim check = TryCast(control, CheckBox)
                        If check IsNot Nothing Then check.MaximumSize = New Size(available, 0)
                        ' A row in a top-down flow has no cell to take its width from: the content width the flow's notes use, or
                        ' the page's when that is narrower (FlowRow). A row in a table cell docks to the cell and is left alone.
                        Dim optionRow = TryCast(control, OptionRowHost)
                        If optionRow IsNot Nothing AndAlso TypeOf optionRow.Tag Is Integer Then
                            optionRow.Width = Math.Max(1, Math.Min(available, LogicalToDeviceUnits(CInt(optionRow.Tag))))
                        End If
                        Dim flow = TryCast(control, FlowLayoutPanel)
                        If flow IsNot Nothing Then
                            flow.MaximumSize = New Size(available, 0)
                            For Each commandButton In flow.Controls.OfType(Of Button)()
                                commandButton.MaximumSize = New Size(Math.Max(1, available - flow.Padding.Horizontal - commandButton.Margin.Horizontal), 0)
                            Next
                            If flow.FlowDirection = FlowDirection.TopDown OrElse flow.Controls.OfType(Of ManagerSettingRow)().Any() Then
                                flow.MinimumSize = New Size(available, 0)
                            End If
                        End If
                        Dim list = TryCast(control, ListView)
                        If list IsNot Nothing Then list.Width = available
                        Dim row = TryCast(control, ManagerSettingRow)
                        If row IsNot Nothing Then
                            If TypeOf row.Parent Is FlowLayoutPanel Then
                                row.MinimumSize = New Size(available, 0)
                                row.Width = available
                            End If
                            row.ArrangeColumns()
                        End If
                    Next
                Finally
                    For Each child In controls.Reverse()
                        child.ResumeLayout(True)
                    Next
                    viewport.ResumeLayout(True)
                End Try
            Next
        Finally
            _fittingSettings = False
        End Try
    End Sub

    Private Sub FitInitialSettingsBounds()
        ' Each destination sizes itself on its own first page: the local-exchange window has no "startup" page,
        ' and a window with no saved bounds of its own must still open (250 section 10.1, kept by 253 R-7).
        Dim page = If(_pages.ContainsKey("startup"), _pages("startup"), _pages.Values.First())
        page.PerformLayout()
        Dim height = page.Controls(0).PreferredSize.Height + If(_remoteTop IsNot Nothing, _remoteTop.PreferredSize.Height, LogicalToDeviceUnits(52)) + _root.Padding.Vertical
        ' The rail as it will actually show: page rows plus the item lists their saved
        ' expansion state reveals (210 section 7.4), the offered cross-window actions, and
        ' the part headings, separators and SFTP sub-heading it draws (FMSWIN-0378).
        Dim rail = SettingsNavRows().Sum(Function(row) row.Height + row.Margin.Vertical) + _root.Padding.Vertical +
            DrawnRailHeadings().Sum(Function(heading) heading.Height + heading.Margin.Vertical)
        ClientSize = New Size(ClientSize.Width, Math.Max(height, rail))
        DpiLayout.ClampToWorkingArea(Me)
    End Sub

    Private Shared Function NavigationFill(palette As ThemePalette, amount As Single) As Color
        If SystemInformation.HighContrast Then Return palette.SurfaceWindow
        Return Color.FromArgb(CInt(palette.SurfaceWindow.R * (1 - amount) + palette.Accent.R * amount),
            CInt(palette.SurfaceWindow.G * (1 - amount) + palette.Accent.G * amount),
            CInt(palette.SurfaceWindow.B * (1 - amount) + palette.Accent.B * amount))
    End Function

    Private Sub ApplySettingsContrast(palette As ThemePalette)
        For Each label In Descendants(Me).OfType(Of Label)()
            label.ForeColor = ThemePalette.ReadableText(label.ForeColor, label.BackColor)
        Next
        For Each button In _navButtons.Values
            Dim surfaces = {button.BackColor, button.FlatAppearance.MouseOverBackColor, button.FlatAppearance.MouseDownBackColor}
            For Each surface In surfaces
                button.ForeColor = ThemePalette.ReadableText(button.ForeColor, surface)
            Next
        Next
    End Sub

    Private Sub RefreshSettingsLanguage(sender As Object, e As EventArgs)
        If IsDisposed Then Return
        Dim loading = _loading
        _loading = True
        SuspendLayout()
        Try
            ' Every container held while the captions change, laid out once after - see LiveControlLocalization.HoldLayout.
            Using LiveControlLocalization.HoldLayout(Me)
                Text = DestinationCaption()
                _navigation.AccessibleName = Text
                _overviewLink.Text = Localization.T("Обзор")
                ApplyHostingState(_hostingSnapshot)
                If _exchangeSnapshot IsNot Nothing Then ApplyExchangeState(_exchangeSnapshot)
                ApplyAccountState()
                ApplyDriveState()
                ApplyProducerState()
                RefreshScheduledLanguage()
                RefreshLiveLanguage()
                RefreshRemoteLanguage()
                UpdateSummaries()
                For Each section In AllSettingsSections()
                    _navButtons(section.Key).Text = SettingsPageCaption(section)
                    _navButtons(section.Key).AccessibleName = _navButtons(section.Key).Text
                    Dim pageTitle As Label = Nothing
                    If _pageTitles.TryGetValue(section.Key, pageTitle) Then pageTitle.Text = SettingsPageTitle(section)
                    Dim selectedGroup = _pageGroups(section.Key).FirstOrDefault(
                        Function(group) group.Id = SelectedItemId(section.Key))
                    _pageLocations(section.Key).Text = LocationLine.ForPage(section.Key, selectedGroup?.Caption)
                    Dim items As List(Of SettingsNavItemButton) = Nothing
                    If _navItems.TryGetValue(section.Key, items) Then
                        For Each item In items
                            item.Text = item.Group.Caption
                            item.AccessibleName = item.Group.Caption
                            toolTip.SetToolTip(item, item.Group.Caption)
                            item.Group.Card.Caption = item.Group.Caption
                        Next
                    End If
                Next
                RefreshRailLanguage()
                RefreshAboutTexts()
                For Each row In Descendants(Me).OfType(Of ManagerSettingRow)()
                    row.Editor.AccessibleName = row.Caption.Text
                    row.Editor.AccessibleDescription = row.Hint.Text
                Next
                If cmbTheme IsNot Nothing Then
                cmbTheme.Items.Clear()
                cmbTheme.Items.AddRange({Localization.T("Как в системе"), Localization.T("Светлая"), Localization.T("Тёмная")})
                cmbTheme.SelectedIndex = CInt(ThemeService.Mode)
                cmbLanguage.SelectedIndex = Localization.CurrentIndex
                End If
                For Each button In _headerCommands
                    button.AccessibleName = SettingsCommandCaption(button.Name)
                    toolTip.SetToolTip(button, button.AccessibleName)
                Next
            End Using
            ArrangeSettingsNavigation()
            FitSettingsContent()
        Finally
            _loading = loading
            ResumeLayout(True)
        End Try
        ' The captions and explanations of the option rows were translated in place (LiveControlLocalization) or by SetCaption;
        ' a row is as tall as its text, so every row is laid out again for the new words.
        OptionRows.ArrangeAll(Me)
    End Sub

    Private NotInheritable Class SettingsWheelSafety
        Implements IMessageFilter
        Private ReadOnly owner As Share_Settings_Form
        Friend Sub New(owner As Share_Settings_Form)
            Me.owner = owner
        End Sub
        Public Function PreFilterMessage(ByRef message As Message) As Boolean Implements IMessageFilter.PreFilterMessage
            If message.Msg <> &H20A OrElse Not owner.Visible OrElse owner._selectedPage.Length = 0 Then Return False
            Dim control As Control = System.Windows.Forms.Control.FromHandle(message.HWnd)
            While control IsNot Nothing AndAlso Not TypeOf control Is ComboBox AndAlso Not TypeOf control Is NumericUpDown
                control = control.Parent
            End While
            If control Is Nothing OrElse control.FindForm() IsNot owner Then Return False
            Dim combo = TryCast(control, ComboBox)
            If combo IsNot Nothing AndAlso combo.DroppedDown Then Return False
            Dim raw = CInt((message.WParam.ToInt64() >> 16) And &HFFFFL)
            Dim delta = If(raw >= &H8000, raw - &H10000, raw)
            Dim viewport = owner._pages(owner._selectedPage)
            Dim lines = SystemInformation.MouseWheelScrollLines
            Dim amount = If(lines < 0, viewport.ClientSize.Height, Math.Max(1, lines) * owner.Font.Height)
            viewport.AutoScrollPosition = New Point(0, Math.Max(0, -viewport.AutoScrollPosition.Y - delta * amount \ 120))
            Return True
        End Function
    End Class
End Class
