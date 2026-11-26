Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>The left menu as a tree (210): each page row keeps its icon, caption, selection
''' tint, accent stripe and focus rectangle and gains a disclosure chevron; the page's former
''' fold groups sit under it as indented rows that draw their own meaning's glyph (L0351, the
''' owner order of 2026-11-18: a SETTINGS-NAVIGATION child level that holds a page-opening
''' child draws a glyph on every child row). SETTINGS-NAVIGATION 2.0 section 2
''' (ticket 243, slice T-7b): a page that has items has TWO targets (rule 4) - the chevron zone
''' at the row's trailing edge only expands or folds the item list, the rest of the row only
''' selects the page - and both are reachable by assistive technology (the row's default
''' action selects, its chevron child is a second action). Clicking an item shows only that
''' group's card in the right pane and focuses its first editor. Choosing a parent resumes
''' its selected item, or its first item on first use. Which pages are expanded is the stored
''' context's <see cref="SettingsPageContext.NavExpanded"/>.
''' The rail is a tree for assistive technology (rule 7): role Outline, rows OutlineItem with
''' Selected / Expanded / Collapsed, ONE tab stop that roves with the focus, and Up / Down /
''' Home / End that move only the focus ring over the VISIBLE rows (<see cref="SettingsRailRules.NextIndex"/>);
''' Enter, Space and a click choose. Sizes are the ordinary pointer tokens (rule 5, <see cref="SettingsRailRules"/>):
''' rows of at least 32 logical px, a 16 px glyph, an 8 px glyph-to-caption gap, a rail as wide as
''' its longest caption needs and no more than 30 percent of the client.</summary>
Partial Public NotInheritable Class Share_Settings_Form
    Implements IThemeAware

    Private ReadOnly _pages As New Dictionary(Of String, Panel)(StringComparer.Ordinal)
    Private ReadOnly _navButtons As New Dictionary(Of String, Button)(StringComparer.Ordinal)
    ''' <summary>The subordinate rows under each page, in display order; their visibility IS
    ''' the page's expanded state in the menu.</summary>
    Private ReadOnly _navItems As New Dictionary(Of String, List(Of SettingsNavItemButton))(StringComparer.Ordinal)
    Private _pageHost As Panel
    Private _pageViewportHost As Panel
    Private _navigation As FlowLayoutPanel
    ''' <summary>The sub-heading of the SFTP sharing pages inside the "Sharing" part of the Manager window's rail (253 R-3,
    ''' FMSWIN-0378): "Phone folders (SFTP)" names the component that owns the Network and Hosting rows under it, so a port or a
    ''' stop action is never read as the exchange server's. Not a row of the tree: it takes no focus, selects nothing and is not
    ''' a tab stop. Nothing when the component is not installed.</summary>
    Private _navSftpHeading As Label
    ''' <summary>The headings and separators of the rail's parts, in display order (FMSWIN-0378, SETTINGS-NAVIGATION 2.4
    ''' item G): static and localized, never focused, never a tab stop, never the selection. Each carries its
    ''' <see cref="RailPart"/> in <c>Tag</c>. A part none of whose pages is installed draws none.</summary>
    Private ReadOnly _navHeadings As New List(Of Label)()
    ''' <summary>The rail's cross-window actions (SETTINGS-NAVIGATION 2.4 item H), one per other settings window the rail
    ''' reaches.</summary>
    Private ReadOnly _navActions As New List(Of SettingsNavActionButton)()
    ''' <summary>The first part of <see cref="RailParts"/> whose heading has not been considered yet while the rail is built.</summary>
    Private _railPartCursor As Integer
    ' The big title label of each page: a scoped title is composed with TF, so a live language switch refreshes it by hand.
    Private ReadOnly _pageTitles As New Dictionary(Of String, Label)()
    Private ReadOnly _pageLocations As New Dictionary(Of String, Label)()
    ''' <summary>The rail's column of the window grid; its width is <see cref="RailColumnPx"/>, not a number.</summary>
    Private _railColumn As ColumnStyle
    Private _arrangingNav As Boolean
    ''' <summary>The window has exactly ONE page and that page has items (the exchange server window): its page row would
    ''' be a lone parent with nothing to choose between, so the row is not shown and its items stand at the top level of the
    ''' rail, always visible, without a chevron or a child indent. The page row object stays (the page registry, the tab-stop
    ''' walk and the language refresh address it by id) but is never a visible row, a tab stop or the selection.</summary>
    Private _flatRail As Boolean
    Private _selectedPage As String = String.Empty
    ''' <summary>The chosen sub-menu per page. Only its card is visible in the right pane.
    ''' On first use the saved viewport anchor restores the item, falling back to the first.</summary>
    Private ReadOnly _selectedItem As New Dictionary(Of String, String)(StringComparer.Ordinal)

    Private Sub BuildSettingsPages()
        _root = New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1,
            .Padding = New Padding(12, 10, 12, 6), .Size = New Size(ClientSize.Width, ClientSize.Height)}
        _root.SuspendLayout()
        ' The rail column starts at the floor of the rules and is set from the real captions by
        ' ArrangeSettingsNavigation (rule 5): never a fixed pixel count.
        _railColumn = New ColumnStyle(SizeType.Absolute, 1)
        _root.ColumnStyles.Add(_railColumn)
        _root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        ' The tree for assistive technology (rule 7): the container is an Outline, its rows OutlineItems.
        _navigation = New FlowLayoutPanel With {.Dock = DockStyle.Fill, .AutoScroll = True,
            .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Margin = New Padding(0, 0, NavColumnGapLogical, 0),
            .AccessibleRole = AccessibleRole.Outline, .AccessibleName = DestinationCaption(), .Name = "managerSettingsRail"}
        _navigation.SuspendLayout()
        _pageHost = New Panel With {.Dock = DockStyle.Fill, .Margin = Padding.Empty}
        _pageHost.SuspendLayout()
        _pageViewportHost = New Panel With {.Dock = DockStyle.Fill}
        _pageHost.Controls.Add(_pageViewportHost)
        _root.Controls.Add(_navigation, 0, 0)
        _root.Controls.Add(_pageHost, 1, 0)
        ' The rail's parts (FMSWIN-0378): every page lands under the heading of its part, and an action part takes its place
        ' in the order between the pages around it.
        Dim parts As RailPart() = RailParts()
        _railPartCursor = 0
        For Each sec As CollapsibleSection In AllSettingsSections()
            sec.Width = Math.Max(1, ClientSize.Width - 300)
            BuildContractGroups(sec)
            Dim id = sec.Key
            _selectedItem(id) = String.Empty
            AddRailPartsThrough(parts, id)
            If SettingsRoutes.IsSftpPage(id) AndAlso _navSftpHeading Is Nothing Then
                _navSftpHeading = NewRailHeading("managerSettingsNavHeading_sftp", Localization.T("Папки для телефона (SFTP)"), False)
                _navigation.Controls.Add(_navSftpHeading)
            End If
            Dim button As New SettingsNavigationButton With {.Text = SettingsPageCaption(sec), .Name = "managerSettingsNav_" & id,
                .PageId = id, .AccessibleName = SettingsPageCaption(sec), .AccessibleRole = AccessibleRole.OutlineItem,
                .FlatStyle = FlatStyle.Flat, .UseVisualStyleBackColor = False, .Width = 240,
                .Height = SettingsRailRules.RowTargetPx(RailFactor()),
                .Padding = New Padding(10, 0, 8, 0), .Margin = New Padding(0, 0, 0, 2),
                .TextAlign = ContentAlignment.MiddleLeft, .ImageAlign = ContentAlignment.MiddleLeft,
                .TextImageRelation = TextImageRelation.ImageBeforeText, .AutoEllipsis = False, .TabStop = False}
            AddHandler button.Disposed, Sub() button.Image?.Dispose()
            button.FlatAppearance.BorderSize = 0
            ' Two targets (rule 4): the row selects, its chevron zone alone expands or folds.
            AddHandler button.Click, Sub() OnSettingsPageClicked(id)
            AddHandler button.DisclosureToggled, Sub() ToggleSettingsNavExpanded(id)
            AddHandler button.KeyDown, AddressOf OnSettingsNavigationKeyDown
            AddHandler button.Paint, AddressOf PaintSettingsNavigation
            AddHandler button.GotFocus, Sub()
                                            NoteNavFocus(button)
                                            button.Invalidate()
                                        End Sub
            AddHandler button.LostFocus, Sub() button.Invalidate()
            _navButtons.Add(id, button)
            _navigation.Controls.Add(button)
            toolTip.SetToolTip(button, button.Text)
            ' The page's former groups as subordinate rows (210 section 4.2): plain 44 px
            ' captions, indented, muted until their page is the selected one. Hidden until
            ' the page's stored expansion says otherwise.
            Dim items As New List(Of SettingsNavItemButton)()
            For Each group In _pageGroups(id)
                Dim item As New SettingsNavItemButton With {.Text = group.Caption,
                    .Name = "managerSettingsNavItem_" & id & "_" & group.Id, .PageId = id, .Group = group,
                    .AccessibleName = group.Caption, .AccessibleRole = AccessibleRole.OutlineItem,
                    .FlatStyle = FlatStyle.Flat, .UseVisualStyleBackColor = False, .Width = 220,
                    .Height = SettingsRailRules.RowTargetPx(RailFactor()),
                    .Margin = New Padding(0, 0, 0, 2), .TextAlign = ContentAlignment.MiddleLeft,
                    .ImageAlign = ContentAlignment.MiddleLeft, .TextImageRelation = TextImageRelation.ImageBeforeText,
                    .AutoEllipsis = False, .Visible = False, .TabStop = False}
                AddHandler item.Disposed, Sub() item.Image?.Dispose()
                item.FlatAppearance.BorderSize = 0
                AddHandler item.Click, Sub() RevealSettingsBlock(id, group, Nothing)
                AddHandler item.KeyDown, AddressOf OnSettingsNavigationKeyDown
                AddHandler item.Paint, AddressOf PaintSettingsNavigation
                AddHandler item.GotFocus, Sub()
                                              NoteNavFocus(item)
                                              item.Invalidate()
                                          End Sub
                AddHandler item.LostFocus, Sub() item.Invalidate()
                items.Add(item)
                _navigation.Controls.Add(item)
                toolTip.SetToolTip(item, item.Text)
            Next
            button.HasItems = items.Count > 0
            _navItems.Add(id, items)
            Dim viewport As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .Visible = False,
                .Name = "managerSettingsPage_" & id, .AccessibleName = sec.Title}
            AddHandler viewport.SizeChanged, Sub() FitSettingsContent(viewport)
            viewport.SuspendLayout()
            Dim content As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .Width = ClientSize.Width - 300,
                .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 1, .Margin = Padding.Empty,
                .Padding = New Padding(4, 0, 12, 0)}
            content.SuspendLayout()
            content.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            Dim title As New Label With {.Text = SettingsPageTitle(sec), .AutoSize = True, .Dock = DockStyle.Fill,
                .Font = New Font(Font.FontFamily, Font.Size * 1.5F, FontStyle.Bold), .Margin = New Padding(0, 0, 0, 8)}
            _pageTitles(id) = title
            If id = "exchange" OrElse id = "exchange-account" OrElse id = "remote-exchange" Then ExchangeMark.Apply(title, 24, AddressOf CompanionAssets.OpenBundledAsset)
            AddHandler title.Disposed, Sub() title.Font.Dispose()
            Dim description As New Label With {.AutoSize = True, .Dock = DockStyle.Fill,
                .Text = SettingsPageDescription(id), .ForeColor = ThemeService.Palette.TextMuted,
                .Margin = New Padding(0, 0, 0, 16)}
            Dim location As New Label With {
                .Name = "shareManagerLocation_" & id, .AutoSize = True, .Dock = DockStyle.Fill,
                .Margin = New Padding(0, 0, 0, 8), .Text = LocationLine.ForPage(id), .UseMnemonic = False
            }
            _pageLocations.Add(id, location)
            AddRow(content, title)
            AddRow(content, location)
            AddRow(content, description)
            sec.PresentAsPage()
            sec.Body.Dock = DockStyle.Fill
            AddRow(content, sec.Body)
            AddHandler content.Disposed, Sub() sec.Dispose()
            viewport.Controls.Add(content)
            _pages.Add(id, viewport)
            _pageViewportHost.Controls.Add(viewport)
            content.ResumeLayout(False)
            viewport.ResumeLayout(False)
        Next
        ' The action parts after the last page: the exchange server window's way back to the Manager window.
        AddRailPartsThrough(parts, Nothing)
        If _navButtons.Count = 1 AndAlso _navItems.Values.First().Count > 0 Then
            _flatRail = True
            Dim onlyRow = DirectCast(_navButtons.Values.First(), SettingsNavRowButton)
            onlyRow.Visible = False
            onlyRow.HasItems = False
            For Each item In _navItems.Values.First()
                item.Visible = True
            Next
        End If
        ' After the flat-rail decision: the tab stop it may move must not land on a page row that is never shown.
        RefreshRailActions()
        BuildSettingsHeader()
        AddHandler _navigation.SizeChanged, Sub() ArrangeSettingsNavigation()
        ' The rail is limited to a share of the client (rule 5), so a window resize re-measures it.
        AddHandler _root.SizeChanged, Sub() ArrangeSettingsNavigation()
        ' One tab stop for the whole rail, and it returns to the selected row when the focus leaves (rule 7).
        AddHandler _navigation.Leave, Sub() ResetNavTabStop()
        ' An action follows its payload (item H): a component installed or removed while the window stays open.
        AddHandler Activated, Sub()
                                  If RefreshRailActions() Then ArrangeSettingsNavigation()
                              End Sub
        _pageHost.ResumeLayout(False)
        _navigation.ResumeLayout(True)
        _root.ResumeLayout(False)
        ArrangeSettingsNavigation()
        ApplySettingsNavigationTheme(ThemeService.Palette)
        RenderSettingsHeader(ThemeService.Palette)
    End Sub

    ' Existing localized task descriptions; no second preference editor or status probe.
    Private Shared Function SettingsPageDescription(id As String) As String
        Select Case id
            Case "startup" : Return Localization.T("Запуск менеджера, тема и язык интерфейса.")
            Case "network" : Return Localization.T("Подключения и доступ к общим папкам.")
            Case "hosting" : Return Localization.T("Режим работы и служба общего доступа.")
            Case "exchange" : Return Localization.T("Сервер обмена, порты и учётные записи.")
            Case "exchange-account" : Return Localization.T("Подключение этого ПК к серверу обмена.")
            Case "remote-exchange" : Return Localization.T("Сервер обмена на другом компьютере: вход, учётные записи, устройства и приглашения.")
            Case "drive" : Return DriveChannelText.PageDescription()
            Case "scheduled" : Return Localization.T("Копирование, перенос, удаление и архивация файлов по расписанию или вручную.")
            Case Live_Broadcast_Form.SettingsPageId : Return Localization.T("Доступ зрителей в локальной сети и показ курсора в живой трансляции.")
            Case Else : Return Localization.T("Версия, лицензия, документация и помощь.")
        End Select
    End Function

    ' --- the rail's parts (FMSWIN-0378, SETTINGS-NAVIGATION 2.4 items G and H) ------------------------------------------

    ''' <summary>What leads a part of the rail: nothing (the first part), a localized caption, or a hairline separator - the
    ''' last for a part of one row whose caption would only repeat the heading (the other window's action, About).</summary>
    Private Enum RailHeadingStyle
        None
        Caption
        Separator
    End Enum

    ''' <summary>One part of a window's rail: its pages in display order, or the one other settings window it opens.</summary>
    Private NotInheritable Class RailPart
        Friend ReadOnly Key As String
        Friend ReadOnly Style As RailHeadingStyle
        Friend ReadOnly Caption As Func(Of String)
        Friend ReadOnly Pages As String()
        Friend ReadOnly Opens As SettingsDestination?

        Friend Sub New(key As String, style As RailHeadingStyle, caption As Func(Of String), pages As String(),
                       Optional opens As SettingsDestination? = Nothing)
            Me.Key = key
            Me.Style = style
            Me.Caption = caption
            Me.Pages = pages
            Me.Opens = opens
        End Sub
    End Class

    ''' <summary>The parts of this window's rail in display order. The Manager window follows the POSITIONING order: the common
    ''' preferences, local sharing, scheduled file operations, the local exchange server's own window, and About last
    ''' (SETTINGS-NAVIGATION: theme and language first, a complete About last). The exchange server window holds its one page
    ''' and the way back to the Manager window. The remote administration window has none: it keeps its own link.</summary>
    Private Function RailParts() As RailPart()
        Select Case Destination
            Case SettingsDestination.Manager
                Return {
                    New RailPart("general", RailHeadingStyle.None, Nothing, {"startup"}),
                    New RailPart("sharing", RailHeadingStyle.Caption, Function() OverviewState.GroupTitle(OverviewGroup.LocalSharing),
                                 {"network", "hosting", "exchange-account", "drive", Live_Broadcast_Form.SettingsPageId}),
                    New RailPart("scheduled", RailHeadingStyle.Caption, Function() OverviewState.GroupTitle(OverviewGroup.ScheduledOperations),
                                 {"scheduled"}),
                    New RailPart("exchange", RailHeadingStyle.Separator, Nothing, Array.Empty(Of String)(), SettingsDestination.ExchangeServer),
                    New RailPart("help", RailHeadingStyle.Separator, Nothing, {"help"})}
            Case SettingsDestination.ExchangeServer
                Return {
                    New RailPart("exchange", RailHeadingStyle.None, Nothing, {"exchange"}),
                    New RailPart("manager", RailHeadingStyle.Separator, Nothing, Array.Empty(Of String)(), SettingsDestination.Manager)}
            Case Else
                Return Array.Empty(Of RailPart)()
        End Select
    End Function

    ''' <summary>The other settings windows this window's rail opens; their lower-left links are not drawn (FMSWIN-0378).</summary>
    Private Function RailActionTargets() As SettingsDestination()
        Return RailParts().Where(Function(part) part.Opens.HasValue).Select(Function(part) part.Opens.Value).ToArray()
    End Function

    ''' <summary>Adds, in display order, the heading of the part that holds <paramref name="pageId"/> and every action part that
    ''' stands before it; a part none of whose pages is installed is passed over and draws nothing. Nothing as the page adds
    ''' the action parts left after the last page.</summary>
    Private Sub AddRailPartsThrough(parts As RailPart(), pageId As String)
        Dim target As Integer = If(pageId Is Nothing, parts.Length,
            Array.FindIndex(parts, Function(part) Array.IndexOf(part.Pages, pageId) >= 0))
        If target < 0 Then Return
        For index As Integer = _railPartCursor To Math.Min(target, parts.Length - 1)
            Dim part As RailPart = parts(index)
            If part.Opens.HasValue Then
                AddRailAction(part.Opens.Value, AddRailHeading(part))
            ElseIf index = target Then
                AddRailHeading(part)
            End If
        Next
        _railPartCursor = Math.Max(_railPartCursor, target + 1)
    End Sub

    ''' <summary>The heading or separator that leads <paramref name="part"/>, added to the rail; Nothing for a part without one.</summary>
    Private Function AddRailHeading(part As RailPart) As Label
        Dim heading As Label = Nothing
        Select Case part.Style
            Case RailHeadingStyle.Caption
                heading = NewRailHeading("managerSettingsNavHeading_" & part.Key, part.Caption(), True)
            Case RailHeadingStyle.Separator
                heading = New Label With {.Name = "managerSettingsNavHeading_" & part.Key, .Text = String.Empty,
                    .AccessibleRole = AccessibleRole.Separator, .AutoSize = False, .UseMnemonic = False, .TabStop = False,
                    .Height = 1, .Margin = New Padding(0, 6, 0, 6)}
            Case Else
                Return Nothing
        End Select
        heading.Tag = part
        _navHeadings.Add(heading)
        _navigation.Controls.Add(heading)
        Return heading
    End Function

    ''' <summary>A static caption of the rail (item G): localized, muted, wraps and grows like a row, never a row of the tree.
    ''' A part heading is bold; the SFTP sub-heading inside the "Sharing" part is not.</summary>
    Private Function NewRailHeading(controlName As String, caption As String, bold As Boolean) As Label
        Dim heading As New Label With {.Name = controlName, .Text = caption, .AccessibleName = caption,
            .AccessibleRole = AccessibleRole.StaticText, .AutoSize = False, .UseMnemonic = False, .TabStop = False,
            .Margin = New Padding(0, 6, 0, 2), .TextAlign = ContentAlignment.MiddleLeft}
        If bold Then
            heading.Font = New Font(_navigation.Font, FontStyle.Bold)
            AddHandler heading.Disposed, Sub() heading.Font.Dispose()
        End If
        Return heading
    End Function

    ''' <summary>The row that opens or raises the <paramref name="target"/> settings window (item H): the rail's caption, glyph,
    ''' keyboard and focus rules, an accessible name that names the other window, and no selection of its own.</summary>
    Private Sub AddRailAction(target As SettingsDestination, heading As Label)
        Dim row As New SettingsNavActionButton With {.Target = target, .Heading = heading, .PageId = String.Empty,
            .Name = "managerSettingsNavAction_" & RailActionKey(target), .Text = RailActionCaption(target),
            .AccessibleName = RailActionName(target), .AccessibleDescription = Localization.T("Открывает отдельное окно настроек"),
            .FlatStyle = FlatStyle.Flat, .UseVisualStyleBackColor = False, .Width = 240,
            .Height = SettingsRailRules.RowTargetPx(RailFactor()),
            .Padding = New Padding(10, 0, 8, 0), .Margin = New Padding(0, 0, 0, 2),
            .TextAlign = ContentAlignment.MiddleLeft, .ImageAlign = ContentAlignment.MiddleLeft,
            .TextImageRelation = TextImageRelation.ImageBeforeText, .AutoEllipsis = False, .TabStop = False, .Visible = False}
        AddHandler row.Disposed, Sub() row.Image?.Dispose()
        row.FlatAppearance.BorderSize = 0
        ' Opening or raising the other window starts no service, opens no port and asks for no elevation: the route only
        ' shows a window (SettingsRoutes), and this window keeps its page, its group, its scroll position and its drafts.
        AddHandler row.Click, Sub() RaiseEvent NavigateRequested(target)
        AddHandler row.KeyDown, AddressOf OnSettingsNavigationKeyDown
        AddHandler row.Paint, AddressOf PaintSettingsNavigation
        AddHandler row.GotFocus, Sub()
                                     NoteNavFocus(row)
                                     row.Invalidate()
                                 End Sub
        AddHandler row.LostFocus, Sub() row.Invalidate()
        _navActions.Add(row)
        _navigation.Controls.Add(row)
        toolTip.SetToolTip(row, row.AccessibleName)
    End Sub

    Private Shared Function RailActionKey(target As SettingsDestination) As String
        Return If(target = SettingsDestination.ExchangeServer, "exchange", "manager")
    End Function

    ''' <summary>The accessible name of an action row: the other window's own caption, without the mark.</summary>
    Private Shared Function RailActionName(target As SettingsDestination) As String
        Return If(target = SettingsDestination.ExchangeServer, Localization.T("Сервер обмена на этом ПК"), Localization.T("Настройки менеджера"))
    End Function

    ''' <summary>The visible caption of an action row: the other window's caption with the mark of a window that opens apart. The
    ''' arrow points to the reading end of the line, so a right-to-left language has its own.</summary>
    Private Shared Function RailActionCaption(target As SettingsDestination) As String
        Return If(target = SettingsDestination.ExchangeServer, Localization.T("Сервер обмена на этом ПК ↗"), Localization.T("Настройки менеджера ↗"))
    End Function

    ''' <summary>Shows each cross-window action, with the separator that leads it, exactly while its window can open here (item
    ''' H: omitted when the payload is absent, reachable when it is installed but stopped - availability reads the payload,
    ''' never the running state, and starts nothing). True when a row came or went.</summary>
    Private Function RefreshRailActions() As Boolean
        Dim changed As Boolean = False
        Dim exchangeInstalled As Boolean = ExchangeProcess.IsAvailable()
        For Each action In _navActions
            Dim offered As Boolean = SettingsRoutes.Available(action.Target, exchangeInstalled)
            If action.Offered <> offered Then changed = True
            action.Offered = offered
            action.Visible = offered
            If action.Heading IsNot Nothing Then action.Heading.Visible = offered
            If Not offered AndAlso action.TabStop Then action.TabStop = False
        Next
        If changed AndAlso Not _navigation.ContainsFocus Then ResetNavTabStop()
        Return changed
    End Function

    ''' <summary>The headings, separators and the SFTP sub-heading the rail draws: an action's separator only while the action
    ''' is offered.</summary>
    Private Function DrawnRailHeadings() As IEnumerable(Of Label)
        Dim hidden As Label() = _navActions.Where(Function(action) Not action.Offered AndAlso action.Heading IsNot Nothing).
            Select(Function(action) action.Heading).ToArray()
        Dim drawn As IEnumerable(Of Label) = _navHeadings.Where(Function(heading) Array.IndexOf(hidden, heading) < 0)
        Return If(_navSftpHeading Is Nothing, drawn, drawn.Concat({_navSftpHeading}))
    End Function

    ''' <summary>The rail's own words in the current language: the part headings, the SFTP sub-heading and the action rows.</summary>
    Private Sub RefreshRailLanguage()
        For Each heading In _navHeadings
            Dim part = DirectCast(heading.Tag, RailPart)
            If part.Caption Is Nothing Then Continue For
            heading.Text = part.Caption()
            heading.AccessibleName = heading.Text
        Next
        If _navSftpHeading IsNot Nothing Then
            _navSftpHeading.Text = Localization.T("Папки для телефона (SFTP)")
            _navSftpHeading.AccessibleName = _navSftpHeading.Text
        End If
        For Each action In _navActions
            action.Text = RailActionCaption(action.Target)
            action.AccessibleName = RailActionName(action.Target)
            action.AccessibleDescription = Localization.T("Открывает отдельное окно настроек")
            toolTip.SetToolTip(action, action.AccessibleName)
        Next
    End Sub

    ''' <summary>The page-and-row reveal (FMSWIN-0378, the deep link of FMSWIN-0379): selects <paramref name="pageId"/>, opens the
    ''' group card that holds the control named <paramref name="rowName"/> - an "Advanced" card included - scrolls to it and
    ''' focuses it, through the path a settings search hit takes. False, with nothing changed, when the page is not in this
    ''' window or none of its rows has that name.</summary>
    Friend Function RevealSettingsRow(pageId As String, rowName As String) As Boolean
        Dim groups As List(Of SettingsNavGroup) = Nothing
        If String.IsNullOrEmpty(pageId) OrElse String.IsNullOrEmpty(rowName) OrElse Not _pageGroups.TryGetValue(pageId, groups) Then Return False
        For Each group In groups
            For Each row In group.Rows
                Dim found As Control = If(row.Name = rowName, row, row.Controls.Find(rowName, True).FirstOrDefault())
                If found Is Nothing Then Continue For
                RevealSettingsBlock(pageId, group, found)
                Return True
            Next
        Next
        Return False
    End Function

    ' --- sizes (SETTINGS-NAVIGATION 2.0 section 2 rule 5; the glyph, the gap and the row are SettingsRailRules') ---
    ' The rail's own horizontal rhythm, logical px.
    ''' <summary>A row's own padding at its reading start.</summary>
    Friend Const NavPaddingStartLogical As Integer = 10
    ''' <summary>A row's own padding at its reading end.</summary>
    Friend Const NavPaddingEndLogical As Integer = 6
    ''' <summary>The one child indent token (rule 4: 8 or 12): a child's glyph column, and its caption, sit this far
    ''' in from the page rows'.</summary>
    Friend Const NavChildIndentLogical As Integer = 12
    ''' <summary>A little room the text renderer needs beyond the measured caption.</summary>
    Friend Const NavRenderSlackLogical As Integer = 2
    ''' <summary>What the list keeps between its rows and its scrollbar.</summary>
    Friend Const NavEdgeLogical As Integer = 8
    ''' <summary>The gap between the rail and the page.</summary>
    Friend Const NavColumnGapLogical As Integer = 12
    ''' <summary>The smallest window the user can drag to, logical px. There is no drawer or overlay rail in this window
    ''' (SETTINGS-NAVIGATION 2.0 rule 6 allows the rail to stay), so the narrowest window must still leave the page
    ''' column 480 logical px in every language: the figure is pinned by SettingsRailTests. Measured (ticket 243 T-7c): at
    ''' 640 the worst page column was 392.7 logical px (ru, Manager, x1.5), because the rail's floor outweighs its 30 percent
    ''' share of a client this small; 730 left 476; 740 leaves 483.</summary>
    Friend Const MinimumWidthLogical As Integer = 740
    Friend Const MinimumHeightLogical As Integer = 360

    ''' <summary>The interface factor of this window (1.0 = 96 dpi): the input of every token of <see cref="UiSizing"/>.</summary>
    Private Function RailFactor() As Single
        If _railFactorOverride > 0.0F Then Return _railFactorOverride
        Return Math.Max(1.0F, DeviceDpi / 96.0F)
    End Function

    ''' <summary>A factor other than the live monitor's, for the rail only (0 = use the monitor's). The tests set it to
    ''' prove the sizes at 100 and 150 percent on a machine that has one display scale; nothing in the product does.</summary>
    Private _railFactorOverride As Single

    Friend Sub SetRailFactor(factor As Single)
        _railFactorOverride = factor
        ArrangeSettingsNavigation()
        ApplySettingsNavigationTheme(ThemeService.Palette)
    End Sub

    ''' <summary>The single-line width of the longest of <paramref name="captions"/> in <paramref name="font"/>, device px.</summary>
    Friend Shared Function LongestCaptionPx(captions As IEnumerable(Of String), font As Font) As Integer
        Dim longest As Integer = 0
        For Each caption As String In captions
            If String.IsNullOrEmpty(caption) Then Continue For
            Dim measured As Integer = TextRenderer.MeasureText(caption, font, New Size(Integer.MaxValue, Integer.MaxValue),
                                                               TextFormatFlags.SingleLine).Width
            If measured > longest Then longest = measured
        Next
        Return longest
    End Function

    ''' <summary>The width of the rail COLUMN (the rail, its scrollbar room and the gap to the page), device px: the
    ''' <see cref="SettingsRailRules.RailWidth"/> of the longest page caption and of the longest item caption (an item's
    ''' caption starts one child indent further in), whichever needs more, never over 30 percent of
    ''' <paramref name="clientWidthPx"/>. The one computation the window and its tests share.</summary>
    Friend Shared Function RailColumnPx(pageCaptions As IEnumerable(Of String), itemCaptions As IEnumerable(Of String),
                                        anyPageHasItems As Boolean, font As Font, factor As Single,
                                        clientWidthPx As Integer, scrollBarPx As Integer) As Integer
        Dim glyph As Integer = SettingsRailRules.GlyphPx(factor)
        Dim gap As Integer = SettingsRailRules.GlyphGapPx(factor)
        Dim common As Integer = UiSizing.DevicePx(NavEdgeLogical + NavColumnGapLogical, factor) + Math.Max(0, scrollBarPx)
        Dim pageChrome As Integer = common + UiSizing.DevicePx(NavPaddingStartLogical + NavPaddingEndLogical + NavRenderSlackLogical, factor) +
            If(anyPageHasItems, SettingsRailRules.RowTargetPx(factor), 0)
        Dim itemChrome As Integer = common + UiSizing.DevicePx(NavPaddingStartLogical + NavChildIndentLogical + NavPaddingEndLogical + NavRenderSlackLogical, factor)
        Dim pageWidth As Integer = SettingsRailRules.RailWidth(LongestCaptionPx(pageCaptions, font), glyph, gap, pageChrome, clientWidthPx)
        Dim itemWidth As Integer = SettingsRailRules.RailWidth(LongestCaptionPx(itemCaptions, font), glyph, gap, itemChrome, clientWidthPx)
        Return Math.Max(pageWidth, itemWidth)
    End Function

    ''' <summary>Sizes the rail from the rules: the column from the real captions (rule 5), every row at least the
    ''' 32 logical px pointer target and taller only when its caption wraps (rule 2: wrap and grow, never clip, never an
    ''' ellipsis), the page rows' chevron zone and the children's indent at the reading start's side. Compact rows
    ''' (owner revision 2026-10-13) stay: the former 44 px minimum read twice too tall, and the 32 px target is the
    ''' ordinary pointer size of the shared contract - the smallest row is not 26 or 34 any more, it is the token.</summary>
    Private Sub ArrangeSettingsNavigation()
        If _arrangingNav OrElse _railColumn Is Nothing OrElse _navButtons.Count = 0 Then Return
        _arrangingNav = True
        _navigation.SuspendLayout()
        Try
            Dim factor As Single = RailFactor()
            Dim rtl = RightToLeft = RightToLeft.Yes
            ' S8: the bar is drawn at this window's dpi, not at the system dpi SystemInformation answers for.
            Dim scrollBar As Integer = UiSizing.VerticalScrollBarWidthForDpi(DeviceDpi)
            Dim glyph As Integer = SettingsRailRules.GlyphPx(factor)
            Dim gap As Integer = SettingsRailRules.GlyphGapPx(factor)
            Dim slack As Integer = UiSizing.DevicePx(NavRenderSlackLogical, factor)
            Dim anyItems As Boolean = _navItems.Values.Any(Function(list) list.Count > 0)
            Dim itemCaptions As IEnumerable(Of String) = _navItems.Values.SelectMany(Function(list) list).Select(Function(i) i.Text)
            Dim railFont As Font = _navButtons.Values.First().Font
            ' An offered cross-window action is a top-level row: its caption sizes the rail like a page row's (FMSWIN-0378).
            Dim actionCaptions As IEnumerable(Of String) = _navActions.Where(Function(row) row.Offered).Select(Function(row) row.Text)
            ' A flat rail has no page rows: its items are the top-level captions, with no chevron zone and no child indent.
            Dim column As Integer = If(_flatRail,
                RailColumnPx(itemCaptions.Concat(actionCaptions), Enumerable.Empty(Of String)(), False, railFont, factor, ClientSize.Width, scrollBar),
                RailColumnPx(_navButtons.Values.Select(Function(b) b.Text).Concat(actionCaptions), itemCaptions, anyItems, railFont, factor, ClientSize.Width, scrollBar))
            If CInt(_railColumn.Width) <> column Then _railColumn.Width = column
            Dim rowWidth As Integer = Math.Max(1, column - UiSizing.DevicePx(NavEdgeLogical + NavColumnGapLogical, factor) - scrollBar)
            Dim start As Integer = UiSizing.DevicePx(NavPaddingStartLogical, factor)
            Dim finish As Integer = UiSizing.DevicePx(NavPaddingEndLogical, factor)
            For Each pair In _navButtons
                Dim row = DirectCast(pair.Value, SettingsNavigationButton)
                ' A page with items keeps the trailing chevron zone (its own, 32 px target) clear of the caption.
                row.DisclosureWidth = If(row.HasItems, SettingsRailRules.RowTargetPx(factor), 0)
                Dim trailing As Integer = finish + row.DisclosureWidth
                row.Padding = If(rtl, New Padding(trailing, 0, start, 0), New Padding(start, 0, trailing, 0))
                row.Width = rowWidth
                Dim room As Integer = Math.Max(1, rowWidth - row.Padding.Horizontal - glyph - gap - slack)
                row.Height = SettingsRailRules.RowHeightPx(factor, TextRenderer.MeasureText(row.Text, row.Font,
                    New Size(room, Integer.MaxValue), TextFormatFlags.WordBreak).Height)
            Next
            ' The part headings (item G) wrap and grow like a row (rule 2) and never widen the rail: only the rows' captions size
            ' it. A separator is one hairline with the rhythm of a heading around it.
            For Each heading In _navHeadings
                If DirectCast(heading.Tag, RailPart).Style = RailHeadingStyle.Separator Then
                    Dim edge As Integer = UiSizing.DevicePx(6, factor)
                    heading.Margin = New Padding(0, edge, 0, edge)
                    heading.Width = rowWidth
                    heading.Height = Math.Max(1, UiSizing.DevicePx(1, factor))
                Else
                    FollowRailFont(heading)
                    FitRailHeading(heading, rowWidth, start, finish, slack, rtl, factor)
                End If
            Next
            ' The SFTP sub-heading names a group inside the "Sharing" part, so it starts one child indent further in.
            If _navSftpHeading IsNot Nothing Then
                FitRailHeading(_navSftpHeading, rowWidth, UiSizing.DevicePx(NavPaddingStartLogical + NavChildIndentLogical, factor),
                               finish, slack, rtl, factor)
            End If
            ' The cross-window actions (item H): a page row's padding and glyph column, no chevron zone.
            For Each action In _navActions
                action.Padding = If(rtl, New Padding(finish, 0, start, 0), New Padding(start, 0, finish, 0))
                action.Width = rowWidth
                Dim actionRoom As Integer = Math.Max(1, rowWidth - action.Padding.Horizontal - glyph - gap - slack)
                action.Height = SettingsRailRules.RowHeightPx(factor, TextRenderer.MeasureText(action.Text, action.Font,
                    New Size(actionRoom, Integer.MaxValue), TextFormatFlags.WordBreak).Height)
            Next
            ' The subordinate indent: one shared token (rule 4), mirrored in RTL (210 section 4.2). The caption starts
            ' where an icon-bearing child's caption would, so a glyph can be added without moving the text.
            Dim childStart As Integer = UiSizing.DevicePx(NavPaddingStartLogical + If(_flatRail, 0, NavChildIndentLogical), factor)
            For Each items In _navItems.Values
                For Each item In items
                    ' An item with a catalogued glyph draws it in the column (glyph + gap) that an item without one leaves empty.
                    Dim hasGlyph As Boolean = SettingsItemGlyph(item.PageId, item.Group.Id).Length > 0
                    Dim indent As Integer = If(hasGlyph, childStart, childStart + glyph + gap)
                    item.Padding = If(rtl, New Padding(finish, 0, indent, 0), New Padding(indent, 0, finish, 0))
                    item.Width = rowWidth
                    Dim room As Integer = Math.Max(1, rowWidth - item.Padding.Horizontal - slack - If(hasGlyph, glyph + gap, 0))
                    item.Height = SettingsRailRules.RowHeightPx(factor, TextRenderer.MeasureText(item.Text, item.Font,
                        New Size(room, Integer.MaxValue), TextFormatFlags.WordBreak).Height)
                Next
            Next
        Finally
            _navigation.ResumeLayout(True)
            _arrangingNav = False
        End Try
    End Sub

    ''' <summary>A heading's padding from the reading start, the row width, and the height its caption needs when it wraps.</summary>
    Private Shared Sub FitRailHeading(heading As Label, rowWidth As Integer, start As Integer, finish As Integer, slack As Integer,
                                      rtl As Boolean, factor As Single)
        heading.Padding = If(rtl, New Padding(finish, 0, start, 0), New Padding(start, 0, finish, 0))
        heading.Width = rowWidth
        Dim room As Integer = Math.Max(1, rowWidth - heading.Padding.Horizontal - slack)
        heading.Height = TextRenderer.MeasureText(heading.Text, heading.Font, New Size(room, Integer.MaxValue),
            TextFormatFlags.WordBreak).Height + UiSizing.DevicePx(4, factor)
    End Sub

    ''' <summary>A bold part heading follows the rail's own font, which a dpi, text-size or script change replaces; the bold copy
    ''' is the heading's own and is disposed when it is replaced.</summary>
    Private Sub FollowRailFont(heading As Label)
        Dim railFont As Font = _navigation.Font
        If heading.Font.Size = railFont.Size AndAlso heading.Font.FontFamily.Equals(railFont.FontFamily) Then Return
        Dim previous As Font = heading.Font
        heading.Font = New Font(railFont, FontStyle.Bold)
        previous.Dispose()
    End Sub

    ' --- the roving tab stop (rule 7) ---------------------------------------------------------------

    ''' <summary>Every row of the tree, visible or not, in display order: the page rows (none on a flat rail), their items and the
    ''' offered cross-window actions (FMSWIN-0378). Headings and separators are not rows.</summary>
    Private Iterator Function AllNavRows() As IEnumerable(Of Button)
        For Each row As SettingsNavRowButton In _navigation.Controls.OfType(Of SettingsNavRowButton)()
            If _flatRail AndAlso TypeOf row Is SettingsNavigationButton Then Continue For
            Dim action = TryCast(row, SettingsNavActionButton)
            If action IsNot Nothing AndAlso Not action.Offered Then Continue For
            Yield row
        Next
    End Function

    ''' <summary>The row that carries the selection: the chosen item while its page is open and its list is shown, the
    ''' page row otherwise.</summary>
    Private Function SelectedNavRow() As Button
        If _selectedPage.Length = 0 OrElse Not _navButtons.ContainsKey(_selectedPage) Then Return Nothing
        Dim chosen = SelectedItemId(_selectedPage)
        If chosen.Length > 0 AndAlso NavExpanded(_selectedPage) Then
            Dim items As List(Of SettingsNavItemButton) = Nothing
            If _navItems.TryGetValue(_selectedPage, items) Then
                For Each item In items
                    If item.Group.Id = chosen Then Return item
                Next
            End If
        End If
        ' A flat rail has no page row to stand in: the first item is the row the tab stop rests on.
        If _flatRail Then Return AllNavRows().FirstOrDefault()
        Return _navButtons(_selectedPage)
    End Function

    ''' <summary>Exactly one row is a tab stop. While the focus is inside the rail it is the row that has the focus (so Tab
    ''' and Shift+Tab leave from where the arrow keys went); at rest it is the selected row.</summary>
    Private Sub SetNavTabStop(target As Button)
        For Each row In AllNavRows()
            Dim wanted = (row Is target)
            If row.TabStop <> wanted Then row.TabStop = wanted
        Next
    End Sub

    Private Sub ResetNavTabStop()
        If _navButtons.Count = 0 Then Return
        Dim selected = SelectedNavRow()
        SetNavTabStop(If(selected, AllNavRows().First()))
    End Sub

    ''' <summary>A row took the focus (mouse or keyboard): it becomes the one tab stop.</summary>
    Private Sub NoteNavFocus(row As Button)
        SetNavTabStop(row)
    End Sub

    ''' <summary>How many rows are a tab stop right now (one, as soon as the rail has a row).</summary>
    Friend Function NavTabStopCount() As Integer
        Return AllNavRows().Count(Function(row) row.TabStop)
    End Function

    ''' <summary>The one row that is the rail's tab stop right now.</summary>
    Friend Function NavTabStopRow() As Button
        Return AllNavRows().FirstOrDefault(Function(row) row.TabStop)
    End Function

    Friend Sub SelectPage(id As String)
        SelectSettingsPage(id)
    End Sub

    ''' <summary>The pages this window has shown at least once: the first visit creates what the page holds and has the
    ''' larger budget (WINDOWS-UI section 5, <see cref="UiTimingKind.PageFirst"/>), a repeat the smaller one.</summary>
    Private ReadOnly _pagesTimed As New HashSet(Of String)(StringComparer.Ordinal)

    Friend Sub SelectSettingsPage(id As String, Optional groupId As String = Nothing)
        If Not _pages.ContainsKey(id) Then Return
        ' The opt-in FMS_UI_TIMING=1 line (L0326, WINDOWS-UI sections 5 and 9): from the user's choice of a page to the
        ' first idle moment after it is shown. Only a page chosen in a window already on screen is a page switch - the
        ' pages selected while the window opens are part of the window's own line (MainWindow.OpenSettings).
        Dim pageStarted As Long = If(settingsWasPresented, UiTiming.Begin(), 0L)
        Dim groups = _pageGroups(id)
        ' A group id an older build stored or linked to lands on the group that holds its rows now (FMSWIN-0378).
        Dim requestedGroup = CurrentSettingsGroupId(id, If(groupId, SelectedItemId(id)))
        Dim selectedGroup = groups.FirstOrDefault(Function(group) group.Id = requestedGroup)
        If selectedGroup Is Nothing Then
            ' The stored anchor is "<page>/<card name>" and the card name ends in the group id.
            Dim anchor = managerSettingsContext.Page(id).AnchorId
            Dim anchorPrefix = id & "/managerSettingsCard_" & id & "_"
            Dim anchorGroup = If(anchor IsNot Nothing AndAlso anchor.StartsWith(anchorPrefix, StringComparison.Ordinal),
                CurrentSettingsGroupId(id, anchor.Substring(anchorPrefix.Length)), Nothing)
            selectedGroup = groups.FirstOrDefault(Function(group) group.Id = anchorGroup)
        End If
        If selectedGroup Is Nothing Then selectedGroup = groups.First()
        If id = _selectedPage AndAlso selectedGroup.Id = SelectedItemId(id) Then
            managerSettingsContext.LastPageId = id
            Return
        End If
        If settingsWasPresented Then CaptureSettingsViewport()
        Dim viewport = _pages(id)
        Dim subtree = Descendants(viewport).Reverse().ToArray()
        For Each control In subtree
            control.SuspendLayout()
        Next
        viewport.SuspendLayout()
        _pageHost.SuspendLayout()
        Try
            If _selectedPage.Length > 0 Then
                If _pages(_selectedPage).ContainsFocus Then
                    Dim target As Button = If(NavExpanded(id),
                        DirectCast(_navItems(id).First(Function(item) item.Group Is selectedGroup), Button), _navButtons(id))
                    target.Focus()
                End If
                _pages(_selectedPage).Visible = False
            End If
            _selectedPage = id
            _selectedItem(id) = selectedGroup.Id
            _pageLocations(id).Text = LocationLine.ForPage(id, selectedGroup.Caption)
            managerSettingsContext.LastPageId = id
            For Each group In groups
                group.Card.Visible = group Is selectedGroup
            Next
            SetGroupExpanded(id, selectedGroup, True)
            _pages(id).Visible = True
            _pages(id).BringToFront()
            If settingsWasPresented Then LoadSelectedSettingsPage()
        Finally
            For Each control In subtree.Reverse()
                control.ResumeLayout(False)
            Next
            viewport.ResumeLayout(True)
            _pageHost.ResumeLayout(True)
        End Try
        ' A page shown for the first time has had no layout at its width: its option rows take their heights now. Before the
        ' window is presented OnLoad lays out every page's rows once the window has its scale.
        If settingsWasPresented Then OptionRows.ArrangeAll(viewport)
        If groupId Is Nothing Then
            RestoreSettingsViewport()
        Else
            viewport.AutoScrollPosition = Point.Empty
        End If
        ApplySettingsNavigationTheme(ThemeService.Palette)
        If pageStarted <> 0 Then
            Dim kind As UiTimingKind = If(_pagesTimed.Add(id), UiTimingKind.PageFirst, UiTimingKind.PageRepeat)
            UiTiming.CompleteAtIdle("manager-settings/" & id, kind, pageStarted)
        End If
    End Sub

    Private Function SelectedItemId(pageId As String) As String
        Dim value As String = Nothing
        Return If(_selectedItem.TryGetValue(pageId, value), value, String.Empty)
    End Function

    ''' <summary>The SELECT target of a page row (SETTINGS-NAVIGATION 2.0 section 2 rule 4, ticket 243 T-7b). Choosing
    ''' the row selects the page and never expands or folds its items - that is the chevron's own target
    ''' (<see cref="ToggleSettingsNavExpanded"/>), so the two never share a gesture. The page row resumes its
    ''' selected item, or selects its first item when the page has not been visited.</summary>
    Private Sub OnSettingsPageClicked(id As String)
        SelectSettingsPage(id)
    End Sub

    ''' <summary>The EXPAND target of a page row: the chevron zone, its accessible child and Left / Right. Folds or
    ''' unfolds the item list and nothing else; the selected page does not change.</summary>
    Private Sub ToggleSettingsNavExpanded(id As String)
        SetSettingsNavExpanded(id, Not NavExpanded(id))
    End Sub

    Private Sub SetSettingsNavExpanded(id As String, expanded As Boolean)
        Dim items As List(Of SettingsNavItemButton) = Nothing
        If Not _navItems.TryGetValue(id, items) OrElse items.Count = 0 Then Return
        ' The items of a flat rail ARE the top level: nothing folds them.
        If _flatRail Then Return
        ' A focused item that is about to be hidden hands the focus to its page row (the tree never loses its focus).
        Dim refocus As Boolean = Not expanded AndAlso items.Any(Function(item) item.Focused)
        managerSettingsContext.Page(id).NavExpanded = expanded
        ' Disclosure changes sibling visibility as one layout transaction. Laying out after each
        ' item repeatedly refits the exchange page, increasingly costly as host actions grow.
        _navigation.SuspendLayout()
        Try
            For Each item In items
                item.Visible = expanded
            Next
        Finally
            _navigation.ResumeLayout(True)
        End Try
        Dim button = DirectCast(_navButtons(id), SettingsNavigationButton)
        Dim changed As Boolean = button.Expanded <> expanded
        button.Expanded = expanded
        button.Invalidate()
        ' Assistive technology hears the disclosure state change (rule 4: Expanded / Collapsed on the parent row).
        If changed Then button.AnnounceStateChange()
        If refocus Then button.Focus()
        ' A tab stop that sits on a row that just went away moves to its page row, focused or not.
        If Not expanded AndAlso items.Any(Function(item) item.TabStop) Then SetNavTabStop(button)
        ' The selected row may be a child that is now hidden (the parent stands in), or a child that just showed.
        If Not _navigation.ContainsFocus Then ResetNavTabStop()
        If id = _selectedPage Then ApplySettingsNavigationTheme(ThemeService.Palette)
    End Sub

    Friend Sub ApplySettingsNavExpansion()
        For Each id As String In _navItems.Keys
            SetSettingsNavExpanded(id, managerSettingsContext.Page(id).NavExpanded)
        Next
    End Sub

    Private Function NavExpanded(id As String) As Boolean
        If _flatRail Then Return True
        Dim page As SettingsPageContext = Nothing
        Return managerSettingsContext.Pages.TryGetValue(id, page) AndAlso page.NavExpanded
    End Function

    ''' <summary>The flattened tree in display order: each page row, then its items while
    ''' they are revealed (210 section 4.5), and the offered cross-window actions in their
    ''' places. Expansion flags, not control visibility, so the walk is correct before the
    ''' window is shown as well.</summary>
    Private Iterator Function SettingsNavRows() As IEnumerable(Of Control)
        For Each row As Button In AllNavRows()
            Dim item = TryCast(row, SettingsNavItemButton)
            If item IsNot Nothing AndAlso Not NavExpanded(item.PageId) Then Continue For
            Yield row
        Next
    End Function

    ''' <summary>The one reveal path for a subordinate item or a search hit: show only its
    ''' group's card, expand it, scroll to its header and focus the requested editor.</summary>
    Private Sub RevealSettingsBlock(pageId As String, group As SettingsNavGroup, editor As Control)
        SelectSettingsPage(pageId, group.Id)
        ' Reveal the chosen child's parent (rule 4): a search hit or a restored context can name an item whose page
        ' row is folded, and a selected row nobody can see is no selection cue at all.
        If Not NavExpanded(pageId) Then SetSettingsNavExpanded(pageId, True)
        Dim viewport = _pages(pageId)
        SetGroupExpanded(pageId, group, True)
        viewport.PerformLayout()
        If editor Is Nothing Then editor = FirstSettingsBlockEditor(group)
        ' The whole card is the target, so its header lands just under the viewport's top.
        viewport.AutoScrollPosition = New Point(0, Math.Max(0, ViewportTop(group.Card.Header) - LogicalToDeviceUnits(8)))
        If editor IsNot Nothing Then editor.Focus()
        ApplySettingsNavigationTheme(ThemeService.Palette)
    End Sub

    Private Sub LoadSelectedSettingsPage()
        ApplyDriveQueueActivity()
        Select Case _selectedPage
            Case "hosting" : EnsureHostingLoaded()
            Case "exchange" : EnsureExchangeLoaded()
            Case "exchange-account" : ApplyAccountState()
            Case "drive" : ApplyDriveState()
            Case Live_Broadcast_Form.SettingsPageId : LoadLiveState()
        End Select
    End Sub

    Private ReadOnly Property ThemesItself As Boolean Implements IThemeAware.ThemesItself
        Get
            Return False
        End Get
    End Property

    Private Sub ApplySettingsTheme(palette As ThemePalette) Implements IThemeAware.ApplyTheme
        ApplySettingsNavigationTheme(palette)
        RenderSettingsHeader(palette)
        ApplyRemoteTheme(palette)
        ApplySettingsContrast(palette)
    End Sub

    Private Sub ApplySettingsNavigationTheme(palette As ThemePalette)
        Dim fill = Color.FromArgb(CInt(palette.SurfaceWindow.R * 0.78 + palette.Accent.R * 0.22),
            CInt(palette.SurfaceWindow.G * 0.78 + palette.Accent.G * 0.22),
            CInt(palette.SurfaceWindow.B * 0.78 + palette.Accent.B * 0.22))
        For Each pair In _navButtons
            Dim button = pair.Value
            ' A folded parent stands in for its selected item while that rail row is hidden.
            Dim selected = pair.Key = _selectedPage AndAlso
                (SelectedItemId(pair.Key).Length = 0 OrElse Not NavExpanded(pair.Key))
            DirectCast(button, SettingsNavRowButton).SetSelected(selected)
            StyleSettingsNavRow(button, selected, False, fill, palette)
            Dim oldImage = button.Image
            button.Image = RenderNavGlyph(SettingsPageGlyph(pair.Key), SettingsNavIconPalette.ResolveInk(button.Name, palette.IsDark,
                    {button.BackColor, button.FlatAppearance.MouseOverBackColor, button.FlatAppearance.MouseDownBackColor},
                    button.ForeColor, SystemInformation.HighContrast))
            oldImage?.Dispose()
            button.Invalidate()
        Next
        ' The item rows: exactly one row - the chosen sub-menu - reads selected, the rest
        ' sit on the plain surface; items of pages other than the shown one read muted.
        For Each pair In _navItems
            For Each item In pair.Value
                ' A folded page's chosen item is hidden and its page row stands in for it, so it does not read selected too.
                Dim selected = pair.Key = _selectedPage AndAlso SelectedItemId(pair.Key) = item.Group.Id AndAlso NavExpanded(pair.Key)
                item.SetSelected(selected)
                StyleSettingsNavRow(item, selected, pair.Key <> _selectedPage, fill, palette)
                Dim glyphId As String = SettingsItemGlyph(pair.Key, item.Group.Id)
                If glyphId.Length > 0 Then
                    ' One glyph treatment for the whole surface (rule 3): an item wears its page's identity ink, never a second one.
                    Dim oldImage = item.Image
                    item.Image = RenderNavGlyph(glyphId, SettingsNavIconPalette.ResolveInk("managerSettingsNav_" & pair.Key, palette.IsDark,
                            {item.BackColor, item.FlatAppearance.MouseOverBackColor, item.FlatAppearance.MouseDownBackColor},
                            item.ForeColor, SystemInformation.HighContrast))
                    oldImage?.Dispose()
                End If
            Next
        Next
        For Each pair In _pageGroups
            For Each grp In pair.Value
                If grp.Card IsNot Nothing Then grp.Card.ApplyPalette(palette)
            Next
        Next
        ' The cross-window actions (item H) never read selected; each draws the open-elsewhere glyph in the identity ink of the
        ' window it opens, pointing to the reading end like the arrow of its caption.
        For Each action In _navActions
            action.SetSelected(False)
            StyleSettingsNavRow(action, False, False, fill, palette)
            Dim meaning As IconMap.IconMeaning = IconMap.GetMeaning(action.Name)
            Dim previousImage = action.Image
            action.Image = RenderNavGlyph(If(meaning Is Nothing, "nav.open-external", meaning.GlyphId),
                SettingsNavIconPalette.ResolveInk(RailActionIdentity(action.Target), palette.IsDark,
                    {action.BackColor, action.FlatAppearance.MouseOverBackColor, action.FlatAppearance.MouseDownBackColor},
                    action.ForeColor, SystemInformation.HighContrast), True)
            previousImage?.Dispose()
        Next
        ' A heading is static text in the muted ink (item G); a separator is a hairline in the border ink.
        For Each heading In _navHeadings
            If DirectCast(heading.Tag, RailPart).Style = RailHeadingStyle.Separator Then
                heading.BackColor = If(SystemInformation.HighContrast, SystemColors.ControlDark, palette.Border)
            Else
                heading.ForeColor = palette.TextMuted
            End If
        Next
        If _navSftpHeading IsNot Nothing Then _navSftpHeading.ForeColor = palette.TextMuted
        ' The selection may have moved to another row: the one tab stop follows it while the focus is elsewhere.
        If Not _navigation.ContainsFocus Then ResetNavTabStop()
    End Sub

    ''' <summary>The rail row whose identity ink an action wears: the first page of the window it opens.</summary>
    Private Shared Function RailActionIdentity(target As SettingsDestination) As String
        Return If(target = SettingsDestination.ExchangeServer, "managerSettingsNav_exchange", "managerSettingsNav_startup")
    End Function

    ''' <summary>The vocabulary glyph at the rail's glyph size (16 logical, <see cref="SettingsRailRules.GlyphPx"/>), padded
    ''' on the side that faces the caption (the right in left-to-right, the left in right-to-left, where the button puts
    ''' the picture at the right edge) by the 8 logical px glyph-to-caption gap, so the gap is the rail's own and not the
    ''' button layout's. Re-rendered whenever the ink or the direction changes. A directional glyph (<paramref name="mirror"/>,
    ''' the open-elsewhere arrow of a cross-window action) is drawn mirrored in right-to-left, the way the viewer's chrome draws
    ''' its directions.</summary>
    Private Function RenderNavGlyph(glyphId As String, ink As Color, Optional mirror As Boolean = False) As Bitmap
        Dim factor As Single = RailFactor()
        Dim tier As Integer = SettingsRailRules.GlyphPx(factor)
        Dim gap As Integer = SettingsRailRules.GlyphGapPx(factor)
        Dim rtl As Boolean = RightToLeft = RightToLeft.Yes
        Dim padded As New Bitmap(tier + gap, tier)
        Try
            padded.SetResolution(96.0F, 96.0F)
            Using glyph As Bitmap = GlyphRenderer.Render(glyphId, tier, ink, AddressOf CompanionAssets.OpenBundledAsset)
                If mirror AndAlso rtl Then glyph.RotateFlip(RotateFlipType.RotateNoneFlipX)
                Using g As Graphics = Graphics.FromImage(padded)
                    g.DrawImageUnscaled(glyph, If(rtl, gap, 0), 0)
                End Using
            End Using
        Catch
            padded.Dispose()
            Throw
        End Try
        Return padded
    End Function

    ''' <summary>The shared row treatment: selection tint (or high-contrast highlight),
    ''' hover and press fills, readable ink - muted when the row belongs to another page.</summary>
    Private Sub StyleSettingsNavRow(button As Button, selected As Boolean, muted As Boolean,
                                    fill As Color, palette As ThemePalette)
        button.BackColor = If(selected, If(SystemInformation.HighContrast, SystemColors.Highlight, fill), palette.SurfaceWindow)
        button.ForeColor = If(selected AndAlso SystemInformation.HighContrast, SystemColors.HighlightText,
                        If(muted, palette.TextMuted, palette.TextPrimary))
        button.FlatAppearance.MouseOverBackColor = NavigationFill(palette, If(selected, 0.3F, 0.18F))
        button.FlatAppearance.MouseDownBackColor = NavigationFill(palette, If(selected, 0.4F, 0.28F))
        If SystemInformation.HighContrast Then
            button.FlatAppearance.MouseOverBackColor = button.BackColor
            button.FlatAppearance.MouseDownBackColor = button.BackColor
        End If
        For Each surface In {button.BackColor, button.FlatAppearance.MouseOverBackColor, button.FlatAppearance.MouseDownBackColor}
            button.ForeColor = ThemePalette.ReadableText(button.ForeColor, surface)
        Next
        button.Invalidate()
    End Sub

    Protected Overrides Sub OnDpiChanged(e As DpiChangedEventArgs)
        MyBase.OnDpiChanged(e)
        ListColumnScale.RescaleAll(Me, e.DeviceDpiNew)
        ArrangeSettingsNavigation()
        FitSettingsContent()
        ApplySettingsNavigationTheme(ThemeService.Palette)
        RenderSettingsHeader(ThemeService.Palette)
    End Sub

    Private Shared Function SettingsPageGlyph(id As String) As String
        ' The remote administration window has one page whose row is never shown (flat rail); it wears the exchange identity.
        Dim meaning = If(IconMap.GetMeaning("managerSettingsNav_" & id), IconMap.GetMeaning("managerSettingsNav_exchange"))
        Return meaning.GlyphId
    End Function

    ''' <summary>The vocabulary glyph of one item row: the glyph of its <c>managerSettingsNavItem_page_group</c> meaning, or
    ''' an empty string. Every child row draws one (L0351, the owner order of 2026-11-18): the six meanings the catalog
    ''' holds and the page-level reuses draw their records, and a meaning marked provisional by its proposal
    ''' (ICON-SET section 15) draws its shipped product drawing under the id it proposes. The caption keeps the column
    ''' the glyph takes either way, so the level stays aligned.</summary>
    Friend Shared Function SettingsItemGlyph(pageId As String, groupId As String) As String
        Dim meaning As IconMap.IconMeaning = IconMap.GetMeaning("managerSettingsNavItem_" & pageId & "_" & groupId)
        Return If(meaning Is Nothing OrElse String.IsNullOrEmpty(meaning.GlyphId), String.Empty, meaning.GlyphId)
    End Function

    ''' <summary>The language switch that changes the reading direction at run time moves the rows' paddings, the chevron
    ''' zone, the stripe and the padded side of every glyph.</summary>
    Protected Overrides Sub OnRightToLeftChanged(e As EventArgs)
        MyBase.OnRightToLeftChanged(e)
        If _navButtons.Count = 0 Then Return
        ArrangeSettingsNavigation()
        ApplySettingsNavigationTheme(ThemeService.Palette)
    End Sub

    Private Sub PaintSettingsNavigation(sender As Object, e As PaintEventArgs)
        Dim button = DirectCast(sender, SettingsNavRowButton)
        Dim rtl = RightToLeft = RightToLeft.Yes
        ' The explicit non-colour selection cue (rule 7): the leading stripe, on the reading start's side.
        If button.Selected Then
            Dim width = LogicalToDeviceUnits(3)
            Using brush As New SolidBrush(If(SystemInformation.HighContrast, button.ForeColor, ThemeService.Palette.Accent))
                e.Graphics.FillRectangle(brush, If(rtl, button.Width - width, 0), 0, width, button.Height)
            End Using
        End If
        Dim pageButton = TryCast(sender, SettingsNavigationButton)
        If pageButton IsNot Nothing AndAlso pageButton.HasItems Then PaintSettingsChevron(pageButton, e.Graphics)
        If button.Focused Then
            Dim inset = LogicalToDeviceUnits(3)
            Using pen As New Pen(If(SystemInformation.HighContrast, button.ForeColor, ThemeService.Palette.Accent), LogicalToDeviceUnits(2))
                e.Graphics.DrawRectangle(pen, inset, inset, Math.Max(1, button.Width - 2 * inset - 1), Math.Max(1, button.Height - 2 * inset - 1))
            End Using
        End If
    End Sub

    ''' <summary>The disclosure chevron in its own target zone at the page row's trailing edge - the same
    ''' collapsibleSection / collapsibleSectionOpen pair the former group headers drew (210 section 4.1). The zone is a
    ''' target of its own (rule 4): it takes a hover fill of its own, and a click on it never selects the page.</summary>
    Private Sub PaintSettingsChevron(button As SettingsNavigationButton, g As Graphics)
        Dim zone As Rectangle = button.DisclosureRect()
        If zone.Width <= 0 Then Return
        If button.DisclosureHot Then
            If SystemInformation.HighContrast Then
                Using pen As New Pen(button.ForeColor)
                    g.DrawRectangle(pen, zone.Left, zone.Top, zone.Width - 1, zone.Height - 1)
                End Using
            Else
                Using brush As New SolidBrush(NavigationFill(ThemeService.Palette, 0.4F))
                    g.FillRectangle(brush, zone)
                End Using
            End If
        End If
        Dim size = UiSizing.DevicePx(UiSizing.MarkerTier, RailFactor())
        Dim x = zone.Left + Math.Max(0, (zone.Width - size) \ 2)
        Dim y = Math.Max(0, (button.Height - size) \ 2)
        Dim meaning = IconMap.GetMeaning(If(button.Expanded, "collapsibleSectionOpen", "collapsibleSection"))
        Dim ink = If(SystemInformation.HighContrast, button.ForeColor,
            SettingsNavIconPalette.ResolveInk("settingsNavGeneral", ThemeService.Palette.IsDark,
                {button.BackColor, ThemeService.Palette.ControlHover}, ThemeService.Palette.TextMuted, False))
        Using glyph As Bitmap = GlyphRenderer.Render(meaning.GlyphId, size, ink, AddressOf CompanionAssets.OpenBundledAsset)
            g.DrawImage(glyph, x, y, size, size)
        End Using
    End Sub

    ''' <summary>The page a flattened-tree row belongs to.</summary>
    Private Shared Function NavRowPageId(row As Control) As String
        Return DirectCast(row, SettingsNavRowButton).PageId
    End Function

    ''' <summary>The tree's keys (rule 7, ticket 243 T-7b). Up, Down, Home and End move only the FOCUS ring over the
    ''' VISIBLE rows (<see cref="SettingsRailRules.NextIndex"/>, no wrap): a page switch is never run by an arrow key.
    ''' Enter and Space choose the focused row through its click path. Left and Right fold and unfold the item list of
    ''' the focused row's page, mirrored in RTL (210 section 4.5); folding from an item hands the focus to its page.</summary>
    Private Sub OnSettingsNavigationKeyDown(sender As Object, e As KeyEventArgs)
        If e.Modifiers <> Keys.None Then Return
        Dim row = TryCast(sender, SettingsNavRowButton)
        If row Is Nothing Then Return
        Dim rtl = RightToLeft = RightToLeft.Yes
        Select Case e.KeyCode
            Case Keys.Up, Keys.Down, Keys.Home, Keys.End
                e.Handled = True
                e.SuppressKeyPress = True
                MoveNavFocus(row, e.KeyCode)
            Case Keys.Return, Keys.Space
                e.Handled = True
                e.SuppressKeyPress = True
                row.PerformClick()
            Case Keys.Left, Keys.Right
                e.Handled = True
                e.SuppressKeyPress = True
                Dim expand = If(e.KeyCode = Keys.Right, Not rtl, rtl)
                Dim pageId = NavRowPageId(row)
                If _navItems.ContainsKey(pageId) AndAlso _navItems(pageId).Count > 0 Then SetSettingsNavExpanded(pageId, expand)
        End Select
    End Sub

    ''' <summary>Moves the focus ring from <paramref name="from"/> to the row <see cref="SettingsRailRules.NextIndex"/>
    ''' names among the visible rows.</summary>
    Private Sub MoveNavFocus(from As Control, key As Keys)
        Dim railKey As RailKey
        Select Case key
            Case Keys.Up : railKey = RailKey.Up
            Case Keys.Down : railKey = RailKey.Down
            Case Keys.Home : railKey = RailKey.Home
            Case Keys.End : railKey = RailKey.End
            Case Else : Return
        End Select
        Dim rows = SettingsNavRows().OfType(Of Button)().ToArray()
        Dim current = Array.IndexOf(rows, from)
        Dim target = SettingsRailRules.NextIndex(current, rows.Length, railKey)
        If target < 0 OrElse target = current Then Return
        SetNavTabStop(rows(target))
        rows(target).Focus()
        _navigation.ScrollControlIntoView(rows(target))
    End Sub

    ''' <summary>The tree row's face for assistive tech (rule 7): role OutlineItem, Selectable and Focusable, Selected on
    ''' the chosen row, Expanded / Collapsed on a page that has items. The default action SELECTS; a page with items has
    ''' ONE child, its chevron (<see cref="NavDisclosureAccessibleObject"/>), whose own default action expands or folds
    ''' (rule 4: distinct targets and distinct accessible actions).</summary>
    Private NotInheritable Class NavRowAccessibleObject
        Inherits Control.ControlAccessibleObject

        Private ReadOnly row As SettingsNavRowButton
        Private disclosure As NavDisclosureAccessibleObject

        Public Sub New(owner As SettingsNavRowButton)
            MyBase.New(owner)
            row = owner
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.OutlineItem
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return Localization.T("Выбрать")
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            row.PerformClick()
        End Sub

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Dim value = MyBase.State Or AccessibleStates.Selectable Or AccessibleStates.Focusable
                If row.Selected Then value = value Or AccessibleStates.Selected
                ' An expandable OutlineItem (210 section 4.6): the disclosure state travels with the row.
                If row.HasItems Then
                    value = value Or If(row.Expanded, AccessibleStates.Expanded, AccessibleStates.Collapsed)
                End If
                Return value
            End Get
        End Property

        Public Overrides Function GetChildCount() As Integer
            Return If(row.HasItems AndAlso TypeOf row Is SettingsNavigationButton, 1, 0)
        End Function

        Public Overrides Function GetChild(index As Integer) As AccessibleObject
            Dim page = TryCast(row, SettingsNavigationButton)
            If index <> 0 OrElse page Is Nothing OrElse Not page.HasItems Then Return Nothing
            If disclosure Is Nothing Then disclosure = New NavDisclosureAccessibleObject(page)
            Return disclosure
        End Function
    End Class

    ''' <summary>The chevron of a page row as an accessible element of its own: a PushButton whose name is the action
    ''' it performs ("Expand" / "Collapse") and whose default action does it. The row's pointer zone and this object are
    ''' the same target.</summary>
    Private NotInheritable Class NavDisclosureAccessibleObject
        Inherits AccessibleObject

        Private ReadOnly row As SettingsNavigationButton

        Friend Sub New(owner As SettingsNavigationButton)
            row = owner
        End Sub

        Public Overrides ReadOnly Property Parent As AccessibleObject
            Get
                Return row.AccessibilityObject
            End Get
        End Property

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PushButton
            End Get
        End Property

        Public Overrides Property Name As String
            Get
                Return Localization.T(If(row.Expanded, "Свернуть", "Развернуть"))
            End Get
            Set(value As String)
            End Set
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return Name
            End Get
        End Property

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Return AccessibleStates.None
            End Get
        End Property

        Public Overrides ReadOnly Property Bounds As Rectangle
            Get
                Return row.RectangleToScreen(row.DisclosureRect())
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            row.ToggleDisclosure()
        End Sub
    End Class

    ''' <summary>A rail row: the keys of a vertical tree belong to the row (the dialog would otherwise walk the focus
    ''' sideways and wrap), Space was answered on key down so the button's own key-up click does not choose twice, and
    ''' selection state changes are announced.</summary>
    Friend MustInherit Class SettingsNavRowButton
        Inherits Button

        Friend PageId As String
        Friend Selected As Boolean
        Friend HasItems As Boolean
        Friend Expanded As Boolean

        ''' <summary>Tells assistive technology that this row's state (Expanded / Collapsed) changed.</summary>
        Friend Sub AnnounceStateChange()
            If IsHandleCreated Then AccessibilityNotifyClients(AccessibleEvents.StateChange, -1)
        End Sub

        ''' <summary>Marks the row selected or not and tells assistive technology when it really changed.</summary>
        Friend Sub SetSelected(value As Boolean)
            If Selected = value Then Return
            Selected = value
            Invalidate()
            If IsHandleCreated Then
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1)
                If value Then AccessibilityNotifyClients(AccessibleEvents.SelectionAdd, -1)
            End If
        End Sub

        Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
            If (keyData And Keys.Modifiers) = Keys.None Then
                Select Case keyData And Keys.KeyCode
                    Case Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.Home, Keys.End, Keys.Return : Return True
                End Select
            End If
            Return MyBase.IsInputKey(keyData)
        End Function

        Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
            If e.KeyCode = Keys.Space AndAlso e.Modifiers = Keys.None Then
                e.Handled = True
                Return
            End If
            MyBase.OnKeyUp(e)
        End Sub

        Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
            Return New NavRowAccessibleObject(Me)
        End Function
    End Class

    ''' <summary>A page row. When the page has items the row has TWO targets (rule 4): the chevron zone at its
    ''' trailing edge raises <see cref="DisclosureToggled"/> and nothing else, every other point raises the ordinary
    ''' <c>Click</c> that selects the page. Mouse down in the zone marks the press; the click that follows is turned into
    ''' the toggle and never reaches the row's own handler. A keyboard or accessibility click has no such press.</summary>
    Private NotInheritable Class SettingsNavigationButton
        Inherits SettingsNavRowButton

        Friend Event DisclosureToggled As EventHandler
        ''' <summary>Width of the chevron zone, device px; 0 for a row without items.</summary>
        Friend DisclosureWidth As Integer
        Private pressedOnDisclosure As Boolean
        Private hotDisclosure As Boolean

        Friend ReadOnly Property DisclosureHot As Boolean
            Get
                Return hotDisclosure
            End Get
        End Property

        ''' <summary>The chevron zone in the row's client coordinates: the reading END of the row (the right in
        ''' left-to-right, the left in right-to-left).</summary>
        Friend Function DisclosureRect() As Rectangle
            If Not HasItems OrElse DisclosureWidth <= 0 Then Return Rectangle.Empty
            Return If(RightToLeft = RightToLeft.Yes, New Rectangle(0, 0, DisclosureWidth, Height),
                      New Rectangle(Width - DisclosureWidth, 0, DisclosureWidth, Height))
        End Function

        ''' <summary>Raises the toggle (the pointer zone and the accessible child both end here).</summary>
        Friend Sub ToggleDisclosure()
            pressedOnDisclosure = False
            RaiseEvent DisclosureToggled(Me, EventArgs.Empty)
        End Sub

        Protected Overrides Sub OnMouseDown(mevent As MouseEventArgs)
            pressedOnDisclosure = mevent.Button = MouseButtons.Left AndAlso DisclosureRect().Contains(mevent.Location)
            MyBase.OnMouseDown(mevent)
        End Sub

        Protected Overrides Sub OnMouseUp(mevent As MouseEventArgs)
            MyBase.OnMouseUp(mevent)
            ' The click of this press, whichever side of mouse-up it is raised on, is delivered inside the same message.
            ' A press that never became a click (released elsewhere) must not turn a later keyboard or accessibility
            ' click into a toggle, so the mark is dropped as soon as the message is done.
            If IsHandleCreated Then BeginInvoke(New Action(Sub() pressedOnDisclosure = False))
        End Sub

        Protected Overrides Sub OnMouseMove(mevent As MouseEventArgs)
            MyBase.OnMouseMove(mevent)
            Dim hot = DisclosureRect().Contains(mevent.Location)
            If hot <> hotDisclosure Then
                hotDisclosure = hot
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            If hotDisclosure Then
                hotDisclosure = False
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnClick(e As EventArgs)
            If pressedOnDisclosure Then
                pressedOnDisclosure = False
                RaiseEvent DisclosureToggled(Me, EventArgs.Empty)
                Return
            End If
            MyBase.OnClick(e)
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            pressedOnDisclosure = False
            MyBase.OnKeyDown(e)
        End Sub
    End Class

    ''' <summary>The active settings section id for in-app context help (CONTEXT-HELP rule 3).</summary>
    Public ReadOnly Property ActiveHelpPageId As String
        Get
            Return If(String.IsNullOrEmpty(_selectedPage), "startup", _selectedPage)
        End Get
    End Property

    ''' <summary>A subordinate row: a plain caption under its page, no icon and no chevron, an OutlineItem of its page
    ''' for assistive tech (210 section 4.6).</summary>
    Friend NotInheritable Class SettingsNavItemButton
        Inherits SettingsNavRowButton

        Friend Group As SettingsNavGroup
    End Class

    ''' <summary>A cross-window action of the rail (FMSWIN-0378, SETTINGS-NAVIGATION 2.4 item H): opens or raises another
    ''' settings window and is never a page, never the selection. Enter, Space, a click and the accessible default action run
    ''' it. A mouse press moves the focus to the row, so the control that had the focus is noted when the button is pressed and
    ''' gets it back BEFORE the other window is raised: this window keeps its focus with its selection, scroll position and
    ''' drafts, and handing the focus back afterwards would bring this window to the front again. A keyboard or accessibility
    ''' click leaves the focus on the row, where the user put it.</summary>
    Friend NotInheritable Class SettingsNavActionButton
        Inherits SettingsNavRowButton

        Private Const WM_LBUTTONDOWN As Integer = &H201

        Friend Target As SettingsDestination
        ''' <summary>Whether the target window can open here; an action whose payload is absent is not shown.</summary>
        Friend Offered As Boolean
        ''' <summary>The separator that leads the action's part, shown exactly while the action is.</summary>
        Friend Heading As Label
        Private focusBeforePress As Control

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WM_LBUTTONDOWN Then
                Dim owner As Form = FindForm()
                Dim active As Control = If(owner Is Nothing, Nothing, owner.ActiveControl)
                focusBeforePress = If(active Is Me, Nothing, active)
            End If
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Sub OnMouseUp(mevent As MouseEventArgs)
            MyBase.OnMouseUp(mevent)
            ' The click of this press is raised inside the same message. A press released elsewhere never became a click, and
            ' a later keyboard click must not move the focus, so the note is dropped once the message is done.
            If IsHandleCreated Then BeginInvoke(New Action(Sub() focusBeforePress = Nothing))
        End Sub

        Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
            focusBeforePress = Nothing
            MyBase.OnKeyDown(e)
        End Sub

        Protected Overrides Sub OnClick(e As EventArgs)
            Dim previous As Control = focusBeforePress
            focusBeforePress = Nothing
            If previous IsNot Nothing AndAlso Not previous.IsDisposed AndAlso previous.CanFocus Then previous.Focus()
            MyBase.OnClick(e)
        End Sub

        Protected Overrides Function CreateAccessibilityInstance() As AccessibleObject
            Return New NavActionAccessibleObject(Me)
        End Function
    End Class

    ''' <summary>The action row's face for assistive technology (item H): a PushButton named after the other window, whose
    ''' default action opens it and whose description says it is a separate window. It is focusable and never Selectable or
    ''' Selected, so a reader never announces it as the chosen page.</summary>
    Private NotInheritable Class NavActionAccessibleObject
        Inherits Control.ControlAccessibleObject

        Private ReadOnly row As SettingsNavActionButton

        Public Sub New(owner As SettingsNavActionButton)
            MyBase.New(owner)
            row = owner
        End Sub

        Public Overrides ReadOnly Property Role As AccessibleRole
            Get
                Return AccessibleRole.PushButton
            End Get
        End Property

        Public Overrides ReadOnly Property DefaultAction As String
            Get
                Return Localization.T("Открыть")
            End Get
        End Property

        Public Overrides Sub DoDefaultAction()
            row.PerformClick()
        End Sub

        Public Overrides ReadOnly Property State As AccessibleStates
            Get
                Return (MyBase.State Or AccessibleStates.Focusable) And Not (AccessibleStates.Selectable Or AccessibleStates.Selected)
            End Get
        End Property
    End Class

End Class
