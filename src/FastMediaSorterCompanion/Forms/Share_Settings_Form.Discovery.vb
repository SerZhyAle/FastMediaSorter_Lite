Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

Partial Public NotInheritable Class Share_Settings_Form
    Private ReadOnly _headerCommands As New List(Of Button)()
    Private _overviewLink As LinkLabel
    Friend Event OverviewRequested As EventHandler

    Private Sub BuildSettingsHeader()
        Dim tools As New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = 52,
            .FlowDirection = FlowDirection.LeftToRight, .WrapContents = False, .Padding = New Padding(4, 0, 4, 4)}
        AddSettingsHeaderCommand(tools, "managerSettingsSearch", AddressOf SearchManagerSettings)
        _overviewLink = LocationHeader.OverviewLink(Sub() RaiseEvent OverviewRequested(Me, EventArgs.Empty))
        tools.Controls.Add(_overviewLink)
        tools.Dock = DockStyle.Fill
        _settingsHeader = New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 52, .ColumnCount = 2, .RowCount = 1}
        _settingsHeader.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _settingsHeader.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 48))
        _settingsHeader.Controls.Add(tools, 0, 0)
        If _remoteTop IsNot Nothing Then
            _settingsHeader.Dock = DockStyle.Fill
            _remoteTop.Controls.Add(_settingsHeader, 0, 0)
        Else
            _pageHost.Controls.Add(_settingsHeader)
            _settingsHeader.SendToBack()
        End If
    End Sub

    Private Sub AddSettingsHeaderCommand(host As Control, name As String, action As Action)
        Dim meaning = IconMap.GetMeaning(name)
        Dim button As New Button With {.Name = name, .Size = New Size(44, 44),
            .AccessibleName = SettingsCommandCaption(name), .Margin = New Padding(0, 0, 8, 0)}
        toolTip.SetToolTip(button, button.AccessibleName)
        AddHandler button.Click, Sub() action()
        AddHandler button.Disposed, Sub() button.Image?.Dispose()
        _headerCommands.Add(button)
        host.Controls.Add(button)
    End Sub

    Private Shared Function SettingsCommandCaption(name As String) As String
        Return Localization.T("Поиск настроек")
    End Function

    Private Sub RenderSettingsHeader(palette As ThemePalette)
        For Each button In _headerCommands
            Dim oldImage = button.Image
            button.Image = GlyphRenderer.Render(IconMap.GetMeaning(button.Name).GlyphId, LogicalToDeviceUnits(20),
                SettingsNavIconPalette.ResolveInk("settingsNavGeneral", palette.IsDark,
                    {button.BackColor, palette.ControlHover}, palette.Accent, SystemInformation.HighContrast),
                AddressOf CompanionAssets.OpenBundledAsset)
            oldImage?.Dispose()
        Next
    End Sub

    Private NotInheritable Class SearchEntry
        Friend PageId As String
        Friend Group As SettingsNavGroup
        Friend Editor As Control
        Friend Title As String
        Friend Hint As String
        Friend PageTitle As String
        Public Overrides Function ToString() As String
            Return LocationLine.ForPage(PageId, Group.Caption) & " / " & Title
        End Function
    End Class

    Private Function SettingsSearchEntries() As List(Of SearchEntry)
        Dim entries As New List(Of SearchEntry)()
        For Each section In AllSettingsSections()
            Dim pageTitle As String = SettingsPageTitle(section)
            For Each group In _pageGroups(section.Key)
                For Each row In group.Rows
                    For Each control In (New Control() {row}).Concat(Descendants(row))
                        Dim settingRow = TryCast(control, ManagerSettingRow)
                        If settingRow IsNot Nothing Then
                            entries.Add(New SearchEntry With {.PageId = section.Key, .Group = group, .Editor = settingRow.Editor,
                                .Title = settingRow.Caption.Text, .Hint = settingRow.Hint.Text, .PageTitle = pageTitle})
                        End If
                        Dim check = TryCast(control, CheckBox)
                        If check IsNot Nothing Then
                            ' In its option row the box carries no text of its own: the caption label does.
                            Dim optionRow = OptionRows.RowOf(check)
                            entries.Add(New SearchEntry With {.PageId = section.Key, .Group = group, .Editor = check,
                                .Title = If(optionRow Is Nothing, check.Text, optionRow.Caption.Text),
                                .Hint = check.AccessibleDescription, .PageTitle = pageTitle})
                        End If
                    Next
                Next
            Next
        Next
        ' L0352: the scheduled page holds the one invocation and no editor rows, so its link is its own search
        ' entry - a search for the feature still finds the page that opens the management window.
        If _secScheduled IsNot Nothing AndAlso _schedOpenWindow IsNot Nothing AndAlso _pageGroups.ContainsKey("scheduled") AndAlso
           _pageGroups("scheduled").Count > 0 Then
            entries.Add(New SearchEntry With {.PageId = "scheduled", .Group = _pageGroups("scheduled")(0), .Editor = _schedOpenWindow,
                .Title = ScheduledPageCaption(), .Hint = _schedOpenWindow.Text, .PageTitle = SettingsPageTitle(_secScheduled)})
        End If
        ' FMSWIN-0387 P4: the External control group's switch is found by the option-row path above; its button sits in a plain
        ' flow row, so it is a search entry of its own - a search for the feature still finds the door to the window.
        If _secAccount IsNot Nothing AndAlso _btnExternalControlOpen IsNot Nothing AndAlso _pageGroups.ContainsKey(_secAccount.Key) Then
            Dim externalGroup As SettingsNavGroup = _pageGroups(_secAccount.Key).FirstOrDefault(Function(g) g.Id = "external-control")
            If externalGroup IsNot Nothing Then
                entries.Add(New SearchEntry With {.PageId = _secAccount.Key, .Group = externalGroup, .Editor = _btnExternalControlOpen,
                    .Title = _btnExternalControlOpen.Text, .Hint = ExternalControlWords.Text(ExternalControlKeys.Name), .PageTitle = SettingsPageTitle(_secAccount)})
            End If
        End If
        Return entries
    End Function

    Private Sub SearchManagerSettings()
        Dim entries = SettingsSearchEntries()
        Using dialog As New Form With {.Text = Localization.T("Поиск настроек"), .ShowInTaskbar = False,
            .MinimizeBox = False, .MaximizeBox = False, .StartPosition = FormStartPosition.CenterParent,
            .ClientSize = New Size(560, 360)},
            query As New TextBox With {.Dock = DockStyle.Top, .AccessibleName = Localization.T("Поиск настроек")},
            results As New ListBox With {.Dock = DockStyle.Fill, .IntegralHeight = False, .HorizontalScrollbar = True,
                .AccessibleName = Localization.T("Поиск настроек")},
            closeButton As New Button With {.Dock = DockStyle.Bottom, .Height = 44, .Text = Localization.T("Закрыть"), .DialogResult = DialogResult.Cancel}
            dialog.SuspendLayout()
            UiLanguage.ApplyTo(dialog)
            dialog.Controls.Add(results)
            dialog.Controls.Add(query)
            dialog.Controls.Add(closeButton)
            ButtonGlyphs.Apply(closeButton, "nav.close", ButtonGlyphRole.Dismissing)
            dialog.CancelButton = closeButton
            Dim fill As Action =
                Sub()
                    results.BeginUpdate()
                    Try
                        results.Items.Clear()
                        For Each entry In entries
                            If (entry.ToString() & " " & entry.Hint & " " & entry.PageTitle).IndexOf(query.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0 Then
                                results.Items.Add(entry)
                            End If
                        Next
                        If results.Items.Count > 0 Then results.SelectedIndex = 0
                    Finally
                        results.EndUpdate()
                    End Try
                End Sub
            AddHandler query.TextChanged, Sub() fill()
            Dim reveal As Action =
                Sub()
                    Dim entry = TryCast(results.SelectedItem, SearchEntry)
                    If entry Is Nothing Then Return
                    dialog.DialogResult = DialogResult.OK
                End Sub
            AddHandler results.DoubleClick, Sub() reveal()
            AddHandler dialog.KeyDown,
                Sub(sender, e)
                    If e.KeyCode = Keys.Enter Then
                        e.SuppressKeyPress = True
                        reveal()
                    End If
                End Sub
            dialog.KeyPreview = True
            fill()
            DpiLayout.ApplyAutoScale(dialog)
            dialog.ResumeLayout(True)
            ThemeService.Attach(dialog)
            DpiLayout.ClampToWorkingArea(dialog)
            If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim chosen = DirectCast(results.SelectedItem, SearchEntry)
            ' The same path a subordinate-item click uses (210 section 5.4): select the
            ' page, show only that group's block, focus the editor.
            RevealSettingsBlock(chosen.PageId, chosen.Group, chosen.Editor)
        End Using
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef message As Message, keyData As Keys) As Boolean
        If keyData = Keys.Escape Then
            Close()
            Return True
        End If
        If keyData = (Keys.Control Or Keys.F) Then
            SearchManagerSettings()
            Return True
        End If
        If keyData = (Keys.Control Or Keys.Tab) OrElse keyData = (Keys.Control Or Keys.Shift Or Keys.Tab) Then
            Dim ids = _pages.Keys.ToArray()
            Dim delta = If((keyData And Keys.Shift) = Keys.Shift, -1, 1)
            Dim index = (Array.IndexOf(ids, _selectedPage) + ids.Length + delta) Mod ids.Length
            SelectSettingsPage(ids(index))
            ' A flat rail has no page row to focus: the selected row (or its first item) takes it.
            Dim target As Control = If(_flatRail, SelectedNavRow(), _navButtons(ids(index)))
            If target IsNot Nothing Then target.Focus()
            Return True
        End If
        Return MyBase.ProcessCmdKey(message, keyData)
    End Function
End Class
