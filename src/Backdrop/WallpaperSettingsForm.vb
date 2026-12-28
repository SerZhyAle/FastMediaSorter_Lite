#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Drawing
Imports System.Globalization
Imports System.Windows.Forms

''' <summary>
''' Compact 13-language settings dialog for the WAVE-PARTICLES 0.16 desktop live wallpaper.
''' Edits palette, intensity, speed, density, theme mode, profile mode, and HKCU Run autostart.
''' Mainline only; compiled to nothing on the net48 fallback.
''' </summary>
Friend NotInheritable Class WallpaperSettingsForm
    Inherits Form

    Private ReadOnly _settings As WallpaperSettings
    Private ReadOnly _onApplied As Action(Of WallpaperSettings)
    Private ReadOnly _onStopAndDisable As Action
    Private ReadOnly _exePath As String
    Private ReadOnly _suppressSave As Boolean

    Private ReadOnly _table As New TableLayoutPanel()
    Private ReadOnly _paletteLabel As New Label()
    Private ReadOnly _paletteCombo As New ComboBox()
    Private ReadOnly _intensityLabel As New Label()
    Private ReadOnly _intensityTrack As New TrackBar()
    Private ReadOnly _intensityValue As New Label()
    Private ReadOnly _speedLabel As New Label()
    Private ReadOnly _speedTrack As New TrackBar()
    Private ReadOnly _speedValue As New Label()
    Private ReadOnly _densityLabel As New Label()
    Private ReadOnly _densityTrack As New TrackBar()
    Private ReadOnly _densityValue As New Label()
    Private ReadOnly _themeLabel As New Label()
    Private ReadOnly _themeCombo As New ComboBox()
    Private ReadOnly _profileLabel As New Label()
    Private ReadOnly _profileCombo As New ComboBox()
    Private ReadOnly _autostartCheck As New CheckBox()
    Private _autostartRow As OptionRowHost
    Private ReadOnly _buttonRow As New FlowLayoutPanel()
    Private ReadOnly _stopDisableButton As New Button()
    Private ReadOnly _saveButton As New Button()
    Private ReadOnly _cancelButton As New Button()

    Private _refreshingItems As Boolean

    Friend Sub New(Optional settings As WallpaperSettings = Nothing,
                   Optional onApplied As Action(Of WallpaperSettings) = Nothing,
                   Optional onStopAndDisable As Action = Nothing,
                   Optional exePath As String = Nothing,
                   Optional suppressSave As Boolean = False)
        _settings = If(settings, WallpaperSettings.Load())
        _onApplied = onApplied
        _onStopAndDisable = onStopAndDisable
        _exePath = If(String.IsNullOrWhiteSpace(exePath), WallpaperAutostart.CurrentExePath(), exePath)
        _suppressSave = suppressSave

        Name = "WallpaperSettingsForm"
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = True
        StartPosition = FormStartPosition.CenterScreen
        AutoScaleMode = AutoScaleMode.Dpi
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        Padding = New Padding(12)

        BuildLayout()
        LoadValuesIntoControls()
        ApplyLocalization()

        Try
            ThemeService.Attach(Me)
            CheckBoxLayout.ApplyTree(Me)
        Catch
            ' Running headless or before ThemeService.Initialize keeps default system colours.
        End Try

        AddHandler Localization.CodeChanged, AddressOf OnLanguageChanged
    End Sub

    Private Sub BuildLayout()
        _table.ColumnCount = 3
        _table.RowCount = 8
        _table.AutoSize = True
        _table.AutoSizeMode = AutoSizeMode.GrowAndShrink
        _table.Dock = DockStyle.Fill
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 220.0F))
        _table.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 58.0F))

        ConfigureLabel(_paletteLabel)
        _paletteCombo.DropDownStyle = ComboBoxStyle.DropDownList
        _paletteCombo.Dock = DockStyle.Fill
        _paletteCombo.Margin = New Padding(6, 4, 4, 4)

        ConfigureLabel(_intensityLabel)
        ConfigureTrackBar(_intensityTrack, 0, 100, 10)
        ConfigureValueLabel(_intensityValue)
        AddHandler _intensityTrack.ValueChanged, Sub(sender, e) UpdateReadouts()

        ConfigureLabel(_speedLabel)
        ConfigureTrackBar(_speedTrack, 25, 200, 25)
        ConfigureValueLabel(_speedValue)
        AddHandler _speedTrack.ValueChanged, Sub(sender, e) UpdateReadouts()

        ConfigureLabel(_densityLabel)
        ConfigureTrackBar(_densityTrack, 0, 100, 10)
        ConfigureValueLabel(_densityValue)
        AddHandler _densityTrack.ValueChanged, Sub(sender, e) UpdateReadouts()

        ConfigureLabel(_themeLabel)
        _themeCombo.DropDownStyle = ComboBoxStyle.DropDownList
        _themeCombo.Dock = DockStyle.Fill
        _themeCombo.Margin = New Padding(6, 4, 4, 4)

        ConfigureLabel(_profileLabel)
        _profileCombo.DropDownStyle = ComboBoxStyle.DropDownList
        _profileCombo.Dock = DockStyle.Fill
        _profileCombo.Margin = New Padding(6, 4, 4, 4)

        _buttonRow.AutoSize = True
        _buttonRow.AutoSizeMode = AutoSizeMode.GrowAndShrink
        _buttonRow.FlowDirection = FlowDirection.RightToLeft
        _buttonRow.WrapContents = False
        _buttonRow.Dock = DockStyle.Fill
        _buttonRow.Margin = New Padding(0, 8, 0, 0)

        _cancelButton.AutoSize = True
        _cancelButton.DialogResult = DialogResult.Cancel
        _cancelButton.Padding = New Padding(10, 3, 10, 3)

        _saveButton.AutoSize = True
        _saveButton.Padding = New Padding(10, 3, 10, 3)
        AddHandler _saveButton.Click, AddressOf OnSaveClick

        _stopDisableButton.AutoSize = True
        _stopDisableButton.Padding = New Padding(10, 3, 10, 3)
        _stopDisableButton.Margin = New Padding(3, 3, 16, 3)
        AddHandler _stopDisableButton.Click, AddressOf OnStopAndDisableClick

        _buttonRow.Controls.Add(_cancelButton)
        _buttonRow.Controls.Add(_saveButton)
        _buttonRow.Controls.Add(_stopDisableButton)

        _table.Controls.Add(_paletteLabel, 0, 0)
        _table.Controls.Add(_paletteCombo, 1, 0)
        _table.SetColumnSpan(_paletteCombo, 2)

        _table.Controls.Add(_intensityLabel, 0, 1)
        _table.Controls.Add(_intensityTrack, 1, 1)
        _table.Controls.Add(_intensityValue, 2, 1)

        _table.Controls.Add(_speedLabel, 0, 2)
        _table.Controls.Add(_speedTrack, 1, 2)
        _table.Controls.Add(_speedValue, 2, 2)

        _table.Controls.Add(_densityLabel, 0, 3)
        _table.Controls.Add(_densityTrack, 1, 3)
        _table.Controls.Add(_densityValue, 2, 3)

        _table.Controls.Add(_themeLabel, 0, 4)
        _table.Controls.Add(_themeCombo, 1, 4)
        _table.SetColumnSpan(_themeCombo, 2)

        _table.Controls.Add(_profileLabel, 0, 5)
        _table.Controls.Add(_profileCombo, 1, 5)
        _table.SetColumnSpan(_profileCombo, 2)

        _autostartRow = DialogOptionRow.Create(_autostartCheck, Nothing,
                                               New Rectangle(0, 0, 360, DialogOptionRow.RowHeightLogical),
                                               DialogOptionRow.EdgeInsetLogical)
        _autostartRow.Dock = DockStyle.Fill
        _autostartRow.Margin = New Padding(0, 4, 0, 4)
        _table.Controls.Add(_autostartRow, 0, 6)
        _table.SetColumnSpan(_autostartRow, 3)

        _table.Controls.Add(_buttonRow, 0, 7)
        _table.SetColumnSpan(_buttonRow, 3)

        Controls.Add(_table)
        AcceptButton = _saveButton
        CancelButton = _cancelButton
    End Sub

    Private Shared Sub ConfigureLabel(label As Label)
        label.AutoSize = True
        label.Anchor = AnchorStyles.Left
        label.Margin = New Padding(4, 6, 8, 6)
    End Sub

    Private Shared Sub ConfigureValueLabel(label As Label)
        label.AutoSize = True
        label.Anchor = AnchorStyles.Left
        label.Margin = New Padding(6, 6, 4, 6)
    End Sub

    Private Shared Sub ConfigureTrackBar(track As TrackBar, minimum As Integer, maximum As Integer, tickFrequency As Integer)
        track.Minimum = minimum
        track.Maximum = maximum
        track.TickFrequency = tickFrequency
        track.SmallChange = 5
        track.LargeChange = 10
        track.AutoSize = False
        track.Height = 28
        track.Dock = DockStyle.Fill
        track.Margin = New Padding(4, 4, 4, 2)
    End Sub

    Private Sub LoadValuesIntoControls()
        PopulateCombos()
        _intensityTrack.Value = ClampTrack(CInt(Math.Round(_settings.Intensity * 100.0R)), _intensityTrack)
        _speedTrack.Value = ClampTrack(CInt(Math.Round(_settings.Speed * 100.0R)), _speedTrack)
        _densityTrack.Value = ClampTrack(CInt(Math.Round(_settings.Density * 100.0R)), _densityTrack)
        _autostartCheck.Checked = _settings.Autostart OrElse (Not _suppressSave AndAlso WallpaperAutostart.IsEnabled())
        UpdateReadouts()
    End Sub

    Private Shared Function ClampTrack(value As Integer, track As TrackBar) As Integer
        Return Math.Max(track.Minimum, Math.Min(track.Maximum, value))
    End Function

    Private Sub PopulateCombos()
        Dim palette As WaveParticlesPalette = _settings.Palette
        Dim themeMode As WallpaperThemeMode = _settings.ThemeMode
        Dim profileMode As WallpaperProfileMode = _settings.ProfileMode

        If _paletteCombo.Items.Count = 4 AndAlso _paletteCombo.SelectedIndex >= 0 Then
            palette = CType(_paletteCombo.SelectedIndex, WaveParticlesPalette)
        End If
        If _themeCombo.Items.Count = 3 AndAlso _themeCombo.SelectedIndex >= 0 Then
            themeMode = CType(_themeCombo.SelectedIndex, WallpaperThemeMode)
        End If
        If _profileCombo.Items.Count = 3 AndAlso _profileCombo.SelectedIndex >= 0 Then
            profileMode = CType(_profileCombo.SelectedIndex, WallpaperProfileMode)
        End If

        _refreshingItems = True
        Try
            _paletteCombo.Items.Clear()
            _paletteCombo.Items.AddRange(New Object() {
                Localization.T("Динамическая"),
                Localization.T("Зелёная"),
                Localization.T("Розовая"),
                Localization.T("Синяя")
            })
            _paletteCombo.SelectedIndex = Math.Max(0, Math.Min(3, CInt(palette)))

            _themeCombo.Items.Clear()
            _themeCombo.Items.AddRange(New Object() {
                Localization.T("Как в системе"),
                Localization.T("Тёмная"),
                Localization.T("Светлая")
            })
            _themeCombo.SelectedIndex = Math.Max(0, Math.Min(2, CInt(themeMode)))

            _profileCombo.Items.Clear()
            _profileCombo.Items.AddRange(New Object() {
                Localization.T("Автоматически"),
                Localization.T("Полный"),
                Localization.T("Облегчённый")
            })
            _profileCombo.SelectedIndex = Math.Max(0, Math.Min(2, CInt(profileMode)))
        Finally
            _refreshingItems = False
        End Try
    End Sub

    Private Sub UpdateReadouts()
        _intensityValue.Text = _intensityTrack.Value.ToString(CultureInfo.CurrentCulture) & "%"
        _speedValue.Text = (CDbl(_speedTrack.Value) / 100.0R).ToString("0.00", CultureInfo.CurrentCulture) & "x"
        _densityValue.Text = _densityTrack.Value.ToString(CultureInfo.CurrentCulture) & "%"
    End Sub

    Private Sub ApplyLocalization()
        SuspendLayout()
        Try
            RightToLeft = If(Localization.IsRightToLeft(), RightToLeft.Yes, RightToLeft.No)
            Text = Localization.T("Анимированные обои")
            _paletteLabel.Text = Localization.T("Палитра")
            _intensityLabel.Text = Localization.T("Интенсивность")
            _speedLabel.Text = Localization.T("Скорость")
            _densityLabel.Text = Localization.T("Плотность")
            _themeLabel.Text = Localization.T("Тема оформления")
            _profileLabel.Text = Localization.T("Профиль")
            _autostartCheck.Text = Localization.T("Запускать вместе с Windows")
            _saveButton.Text = Localization.T("Сохранить")
            _cancelButton.Text = Localization.T("Отмена")
            _stopDisableButton.Text = Localization.T("Остановить и отключить")
            PopulateCombos()
            ApplyScriptFont()
        Finally
            ResumeLayout(True)
        End Try
        ' A longer caption wraps: the row takes the height it needs once the window has its scale.
        If IsHandleCreated Then _autostartRow.Arrange()
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        _autostartRow.Arrange()
    End Sub

    Private Sub ApplyScriptFont()
        Dim familyName As String = Localization.FontFamily()
        If String.IsNullOrEmpty(familyName) Then Return
        Try
            ApplyFontRecursive(Me, familyName)
        Catch
        End Try
    End Sub

    Private Shared Sub ApplyFontRecursive(parent As Control, familyName As String)
        For Each child As Control In parent.Controls
            If Not String.Equals(child.Font.FontFamily.Name, familyName, StringComparison.OrdinalIgnoreCase) Then
                child.Font = New Font(familyName, child.Font.Size, child.Font.Style)
            End If
            If child.HasChildren Then ApplyFontRecursive(child, familyName)
        Next
    End Sub

    Private Sub OnLanguageChanged(sender As Object, e As EventArgs)
        If IsDisposed Then Return
        If InvokeRequired Then
            Try
                BeginInvoke(New Action(AddressOf ApplyLocalization))
            Catch
            End Try
            Return
        End If
        ApplyLocalization()
    End Sub

    Private Sub OnSaveClick(sender As Object, e As EventArgs)
        If _refreshingItems Then Return
        _settings.Palette = CType(Math.Max(0, _paletteCombo.SelectedIndex), WaveParticlesPalette)
        _settings.Intensity = CDbl(_intensityTrack.Value) / 100.0R
        _settings.Speed = CDbl(_speedTrack.Value) / 100.0R
        _settings.Density = CDbl(_densityTrack.Value) / 100.0R
        _settings.ThemeMode = CType(Math.Max(0, _themeCombo.SelectedIndex), WallpaperThemeMode)
        _settings.ProfileMode = CType(Math.Max(0, _profileCombo.SelectedIndex), WallpaperProfileMode)
        _settings.Autostart = _autostartCheck.Checked

        If Not _suppressSave Then
            _settings.Save()
            WallpaperAutostart.SyncFromSettings(_settings, _exePath)
            WallpaperAutostart.SignalReload()
        End If

        If _onApplied IsNot Nothing Then _onApplied(_settings)
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Sub OnStopAndDisableClick(sender As Object, e As EventArgs)
        _settings.Autostart = False
        If Not _suppressSave Then
            _settings.Save()
            WallpaperAutostart.Disable()
            If _onStopAndDisable Is Nothing Then
                WallpaperAutostart.SignalStop()
                WallpaperDesktopHost.RefreshDesktopWallpaper()
            End If
        End If
        If _onStopAndDisable IsNot Nothing Then _onStopAndDisable()
        If Not IsDisposed Then
            DialogResult = DialogResult.Abort
            Close()
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            RemoveHandler Localization.CodeChanged, AddressOf OnLanguageChanged
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
#End If
