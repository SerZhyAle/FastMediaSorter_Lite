Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The overview view of the Share Manager's main window (ticket FMSWIN-0376): one card per installed and offered
''' part, in the POSITIONING order, each with its state, at most one warning and at most three actions. The folder
''' sharing content is the window's second view, reached from a card and left through "Обзор" in its header row.
'''
''' Opening the overview starts nothing: the folder view's entry (<see cref="EnterAsync"/>, which may start the
''' worker) runs only when the user goes to the folder view or a folder request arrives. The SFTP card's state is
''' the window's own 10 s status read (<see cref="RefreshStatsAsync"/>), never a second probe.
''' </summary>
Partial Public NotInheritable Class MainWindow

    Private Enum MainView
        Overview = 0
        Folders = 1
    End Enum

    Private _view As MainView = MainView.Overview
    Private _pnlOverview As Panel
    Private _overviewBody As TableLayoutPanel
    Private _folderHeader As TableLayoutPanel
    Private _lnkBackToOverview As LinkLabel
    Private _lblFolderViewTitle As Label
    ''' <summary>The folder view's one entry; Nothing until the user (or a folder request) opened that view.</summary>
    Private _folderEntry As Task
    ''' <summary>The last status of the window's status read, for the SFTP card.</summary>
    Private _overviewSftp As WorkerStatus
    Private _overviewRefreshInFlight As Boolean
    Private _overviewRefreshAgain As Boolean
    Private _fontOverviewGroup As Font
    Private _fontOverviewTitle As Font

    ''' <summary>Opens the live broadcast window the tray owns (set by the tray; Nothing in a window without one).</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property OpenLiveBroadcastWindow As Action
    ''' <summary>Opens the StreamsPlayer broadcasts window the tray owns.</summary>
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property OpenStreamsBroadcastsWindow As Action

    ' --- building --------------------------------------------------------------------------------------

    Private Sub BuildOverview()
        _overviewBody = New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 1, .Padding = New Padding(14, 10, 14, 10)}
        _overviewBody.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _pnlOverview = New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .Visible = True}
        _pnlOverview.Controls.Add(_overviewBody)

        _folderHeader = New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2, .Padding = New Padding(12, 6, 12, 0), .Visible = False}
        _folderHeader.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _folderHeader.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))
        _lnkBackToOverview = New LinkLabel With {.AutoSize = True, .Margin = New Padding(0, 0, 16, 0)}
        AddHandler _lnkBackToOverview.LinkClicked, Sub() ShowOverview()
        _lblFolderViewTitle = New Label With {.AutoSize = True, .Margin = New Padding(0)}
        _folderHeader.Controls.Add(_lnkBackToOverview, 0, 0)
        _folderHeader.Controls.Add(_lblFolderViewTitle, 1, 0)
        ApplyOverviewTexts()
    End Sub

    Private Sub ApplyOverviewTexts()
        If _lnkBackToOverview Is Nothing Then Return
        ' The arrow is part of the translated text: right-to-left languages point it the other way.
        _lnkBackToOverview.Text = Localization.T("← Обзор")
        _lblFolderViewTitle.Text = Localization.T("Общий доступ к папкам")
    End Sub

    ' --- the two views ---------------------------------------------------------------------------------

    ''' <summary>Shows the overview. Called by a plain open and by the folder view's "Обзор".</summary>
    Friend Sub ShowOverview()
        If IsDisposed Then Return
        If _folderEntry IsNot Nothing AndAlso _status IsNot Nothing Then _overviewSftp = _status
        _view = MainView.Overview
        ApplyGate()
        Dim t As Task = RefreshOverviewAsync()
    End Sub

    ''' <summary>Shows the folder sharing view, entering it once (the worker start of the old window open happens
    ''' here, on the user's request). Awaitable by the flows that need the folder list loaded.</summary>
    Private Function EnsureFolderViewAsync() As Task
        _view = MainView.Folders
        ApplyGate()
        If _folderEntry Is Nothing Then _folderEntry = EnterAsync()
        Return _folderEntry
    End Function

    ''' <summary>Applies the view to the panels. The enable overlay belongs to the folder view only.</summary>
    Private Sub ApplyViewVisibility(featuresEnabled As Boolean)
        Dim folders As Boolean = _view = MainView.Folders
        If _pnlOverview IsNot Nothing Then _pnlOverview.Visible = Not folders
        If _folderHeader IsNot Nothing Then _folderHeader.Visible = folders
        pnlContent.Visible = folders AndAlso featuresEnabled
        pnlEnable.Visible = folders AndAlso Not featuresEnabled
        If Not folders Then
            _pnlOverview.BringToFront()
        ElseIf featuresEnabled Then
            pnlContent.BringToFront()
        Else
            pnlEnable.BringToFront()
        End If
    End Sub

    ' --- state -----------------------------------------------------------------------------------------

    ''' <summary>Called with every status the window's 10 s read gets (Nothing when the worker did not answer).</summary>
    Private Sub NoteOverviewStatus(st As WorkerStatus)
        _overviewSftp = st
        If _view = MainView.Overview Then
            Dim t As Task = RefreshOverviewAsync()
        End If
    End Sub

    ''' <summary>Reads the inputs - the cheap ones here, the ones that touch the disk, the registry or the service
    ''' manager off the UI thread - builds the model and renders it. Reads only: no worker, listener, network or elevation.</summary>
    Private Async Function RefreshOverviewAsync() As Task
        If IsDisposed OrElse _overviewBody Is Nothing Then Return
        If _overviewRefreshInFlight Then
            _overviewRefreshAgain = True
            Return
        End If
        _overviewRefreshInFlight = True
        Try
            Do
                _overviewRefreshAgain = False
                Dim inputs As OverviewInputs = ReadOverviewInputsOnUi()
                Dim exchangeInstalled As Boolean = inputs.ExchangeServerInstalled
                Dim scheduledInstalled As Boolean = inputs.ScheduledInstalled
                Dim background = Await Task.Run(Function() ReadOverviewBackground(exchangeInstalled, scheduledInstalled))
                If IsDisposed Then Return
                inputs.ServiceHost = background.ServiceHost
                inputs.AutostartOn = background.Autostart
                inputs.ScheduledPaused = background.Paused
                inputs.ExchangeServerKind = background.ExchangeKind
                inputs.Now = DateTime.Now
                OverviewState.ReadScheduled(background.Operations, inputs.Now, inputs)
                _lastOverviewInputs = inputs
                RenderOverview(OverviewState.Build(inputs))
            Loop While _overviewRefreshAgain AndAlso Not IsDisposed
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: reading the state", ex)
        Finally
            _overviewRefreshInFlight = False
        End Try
    End Function

    Private Function ReadOverviewInputsOnUi() As OverviewInputs
        Dim inputs As New OverviewInputs()
        Dim st As WorkerStatus = _overviewSftp
        inputs.SftpInstalled = WorkerProcess.IsAvailable()
        inputs.ServerFeaturesOn = ServerFeatures.IsEnabled()
        inputs.WorkerAnswered = st IsNot Nothing
        If st IsNot Nothing Then
            inputs.SftpRunning = st.Running
            inputs.Port = If(st.Running, st.ListenPort, If(st.DesiredPort > 0, st.DesiredPort, st.ListenPort))
            inputs.FolderCount = If(st.Roots Is Nothing, 0, st.Roots.Count)
            inputs.PortWarning = If(ShareController.PortWarning(st), "")
            If st.Running AndAlso st.ListenPort > 0 Then
                inputs.PortVerdict = SharePortCheck.VerdictFor(st.ListenPort)
                inputs.PortBlockedLine = PortCheckWarning(PortVerdict.Blocked, st.ListenPort)
            End If
        ElseIf inputs.SftpInstalled AndAlso inputs.ServerFeaturesOn Then
            ' The sentence for a worker that refused or holds the pipe; "" when it simply is not running.
            inputs.Refusal = If(ShareController.RefusalMessage(), "")
        End If
        inputs.BroadcastsOffered = BroadcastPage.ShouldOffer(st)
        inputs.LiveOffered = LiveBroadcastHost.Offered()
        If inputs.LiveOffered Then
            Dim live As LiveProducerState = LiveBroadcastHost.CurrentState()
            inputs.LiveRunning = live IsNot Nothing AndAlso live.Running
            If inputs.LiveRunning Then inputs.LiveSource = If(live.SourceName, "")
        End If
        inputs.AccountOffered = ExchangeFeatures.IsEnabled()
        If inputs.AccountOffered Then
            Dim account As ExchangeDeviceStatus = ShareManagerObserve.CurrentExchangeStatus()
            inputs.AccountConfigured = account IsNot Nothing AndAlso account.Configured
            If account IsNot Nothing Then inputs.AccountState = account.State
        End If
        inputs.ExchangeServerInstalled = ExchangeProcess.IsAvailable()
        inputs.ScheduledInstalled = ScheduledHost.IsOffered()
        Return inputs
    End Function

    Private Structure OverviewBackgroundRead
        Public ServiceHost As Boolean
        Public Autostart As Boolean
        Public Paused As Boolean
        Public Operations As List(Of ScheduledOperation)
        Public ExchangeKind As ExchangeRunKind
    End Structure

    ''' <summary>The reads that may block for a moment: the service manager, the registry, the operation files and the
    ''' local exchange server's process and service state (the same two reads as the tray's item).</summary>
    Private Shared Function ReadOverviewBackground(exchangeInstalled As Boolean, scheduledInstalled As Boolean) As OverviewBackgroundRead
        Dim result As New OverviewBackgroundRead With {.ExchangeKind = ExchangeRunKind.Unreadable}
        Try
            result.ServiceHost = ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: host mode", ex)
        End Try
        Try
            result.Autostart = AutostartManager.IsEnabled()
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: autostart", ex)
        End Try
        If scheduledInstalled Then
            Try
                result.Paused = ScheduledSettings.Paused
                result.Operations = New ScheduledStore(ScheduledStore.DefaultFolder()).LoadAll()
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager overview: scheduled operations", ex)
            End Try
        End If
        If exchangeInstalled Then
            Try
                Dim serviceExists As Boolean = ExchangeService.Exists()
                Dim state As ServiceControl.ServiceState = If(serviceExists, ExchangeService.QueryState(), ServiceControl.ServiceState.NotInstalled)
                result.ExchangeKind = ExchangeText.TrayKind(ExchangeProcess.RunningPid() > 0, serviceExists, state)
            Catch ex As Exception
                AppFileLogger.LogException("Share Manager overview: exchange server state", ex)
            End Try
        End If
        Return result
    End Function

    ' --- rendering -------------------------------------------------------------------------------------

    Private Sub EnsureOverviewFonts()
        If _fontOverviewGroup Is Nothing Then _fontOverviewGroup = New Font(Me.Font, FontStyle.Bold)
        If _fontOverviewTitle Is Nothing Then _fontOverviewTitle = New Font(Me.Font, FontStyle.Bold)
    End Sub

    Private Sub DisposeOverviewFonts()
        Try
            If _fontOverviewGroup IsNot Nothing Then _fontOverviewGroup.Dispose()
            If _fontOverviewTitle IsNot Nothing Then _fontOverviewTitle.Dispose()
        Catch
        End Try
        _fontOverviewGroup = Nothing
        _fontOverviewTitle = Nothing
    End Sub

    Private Sub RenderOverview(model As OverviewModel)
        If IsDisposed OrElse model Is Nothing Then Return
        EnsureOverviewFonts()
        Dim palette As ThemePalette = ThemeService.Palette
        _pnlOverview.SuspendLayout()
        _overviewBody.SuspendLayout()
        Try
            Dim old As New List(Of Control)()
            For Each c As Control In _overviewBody.Controls
                old.Add(c)
            Next
            _overviewBody.Controls.Clear()
            _overviewBody.RowStyles.Clear()
            For Each c As Control In old
                toolTip.SetToolTip(c, Nothing)
                c.Dispose()
            Next

            Dim row As Integer = 0
            ' The background line and its help mark.
            Dim backRow As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
                .WrapContents = True, .Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 10)}
            Dim lblBack As New Label With {.AutoSize = True, .Text = model.BackgroundLine, .Margin = New Padding(0, 3, 6, 0)}
            Dim lnkHelp As New LinkLabel With {.AutoSize = True, .Text = "[?]", .Margin = New Padding(0, 3, 0, 0)}
            toolTip.SetToolTip(lblBack, model.BackgroundHelp)
            toolTip.SetToolTip(lnkHelp, model.BackgroundHelp)
            Dim helpText As String = model.BackgroundHelp
            AddHandler lnkHelp.LinkClicked, Sub() ManagerBox.Show(Me, helpText, ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Information)
            backRow.Controls.Add(lblBack)
            backRow.Controls.Add(lnkHelp)
            AddOverviewRow(backRow, row)

            Dim lastGroup As Integer = -1
            For Each card As OverviewCard In model.Cards
                If CInt(card.Group) <> lastGroup Then
                    lastGroup = CInt(card.Group)
                    Dim heading As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Font = _fontOverviewGroup,
                        .Text = OverviewState.GroupTitle(card.Group), .Margin = New Padding(0, If(row > 1, 12, 4), 0, 4)}
                    AddOverviewRow(heading, row)
                End If
                AddOverviewRow(BuildCard(card, palette), row)
            Next
            ' The foot (FMSWIN-0379): the task drop-down and "is everything working" (MainWindow.Diagnostics.vb).
            AddOverviewRow(BuildOverviewFoot(), row)
        Finally
            _overviewBody.ResumeLayout(True)
            _pnlOverview.ResumeLayout(True)
        End Try
    End Sub

    Private Sub AddOverviewRow(c As Control, ByRef row As Integer)
        _overviewBody.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _overviewBody.RowCount = row + 1
        _overviewBody.Controls.Add(c, 0, row)
        row += 1
    End Sub

    Private Shared Function MarkText(mark As OverviewMark) As String
        Select Case mark
            Case OverviewMark.Working : Return ChrW(&H25CF)    ' black circle
            Case OverviewMark.Attention : Return ChrW(&H25B2)  ' black up-pointing triangle
            Case OverviewMark.Problem : Return ChrW(&H25A0)    ' black square
            Case Else : Return ChrW(&H25CB)                    ' white circle
        End Select
    End Function

    Private Shared Function MarkColor(mark As OverviewMark, palette As ThemePalette) As Color
        Select Case mark
            Case OverviewMark.Working : Return palette.Success
            Case OverviewMark.Attention : Return palette.Warning
            Case OverviewMark.Problem : Return palette.Danger
            Case Else : Return palette.TextMuted
        End Select
    End Function

    Private Shared Function ActionGlyph(action As OverviewAction) As String
        Select Case action
            Case OverviewAction.EnableSharing, OverviewAction.ResumeSchedule, OverviewAction.EnableAutostart : Return "action.run"
            Case OverviewAction.ShareFolders : Return "action.share"
            Case OverviewAction.NetworkSettings : Return "system.internet"
            Case OverviewAction.OpenLiveBroadcast, OverviewAction.OpenStreamsBroadcasts : Return "media.cast"
            Case Else : Return "nav.forward"
        End Select
    End Function

    Private Function BuildCard(card As OverviewCard, palette As ThemePalette) As Control
        Dim t As New TableLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Dock = DockStyle.Fill,
            .ColumnCount = 3, .Margin = New Padding(0, 0, 0, 8)}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F))

        Dim mark As New Label With {.AutoSize = True, .Text = MarkText(card.Mark), .ForeColor = MarkColor(card.Mark, palette),
            .Margin = New Padding(0, 0, 6, 0)}
        Dim title As New Label With {.AutoSize = True, .Text = card.Title, .Font = _fontOverviewTitle, .Margin = New Padding(0, 0, 16, 0)}
        Dim state As New Label With {.AutoSize = True, .Dock = DockStyle.Fill, .Text = card.StateLine, .Margin = New Padding(0)}
        t.Controls.Add(mark, 0, 0)
        t.Controls.Add(title, 1, 0)
        t.Controls.Add(state, 2, 0)

        Dim nextRow As Integer = 1
        If card.Warning IsNot Nothing Then
            Dim warnRow As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = True,
                .Dock = DockStyle.Fill, .Margin = New Padding(0, 4, 0, 0)}
            Dim warnText As New Label With {.AutoSize = True, .Text = card.Warning.Text, .ForeColor = MarkColor(If(card.Mark = OverviewMark.Problem, OverviewMark.Problem, OverviewMark.Attention), palette),
                .MaximumSize = New Size(Math.Max(LogicalToDeviceUnits(240), _overviewBody.ClientSize.Width - LogicalToDeviceUnits(80)), 0),
                .Margin = New Padding(0, 4, 8, 0)}
            Dim warnAction As OverviewAction = card.Warning.Action
            Dim warnButton As New Button With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = card.Warning.ActionText,
                .Padding = New Padding(8, 2, 8, 2), .Margin = New Padding(0, 0, 0, 0)}
            ButtonGlyphs.Apply(warnButton, ActionGlyph(warnAction))
            AddHandler warnButton.Click, Sub() OnOverviewAction(warnAction)
            warnRow.Controls.Add(warnText)
            warnRow.Controls.Add(warnButton)
            t.Controls.Add(warnRow, 1, nextRow)
            t.SetColumnSpan(warnRow, 2)
            nextRow += 1
        End If

        If card.Buttons.Count > 0 Then
            Dim buttons As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = True,
                .Dock = DockStyle.Fill, .Margin = New Padding(0, 4, 0, 0)}
            Dim first As Boolean = True
            For Each b As OverviewButton In card.Buttons
                Dim action As OverviewAction = b.Action
                Dim btn As New Button With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Text = b.Text,
                    .Padding = New Padding(8, 2, 8, 2), .Margin = New Padding(0, 0, 6, 0)}
                If first Then btn.Font = _fontOverviewTitle
                first = False
                ButtonGlyphs.Apply(btn, ActionGlyph(action))
                AddHandler btn.Click, Sub() OnOverviewAction(action)
                buttons.Controls.Add(btn)
            Next
            t.Controls.Add(buttons, 1, nextRow)
            t.SetColumnSpan(buttons, 2)
        End If
        Return t
    End Function

    ' --- actions ---------------------------------------------------------------------------------------

    ''' <summary>Every card action goes to an entry point that already exists.</summary>
    Private Async Sub OnOverviewAction(action As OverviewAction)
        If IsDisposed OrElse _busy Then Return
        Try
            Select Case action
                Case OverviewAction.EnableSharing
                    OnEnableServer(Me, EventArgs.Empty)
                Case OverviewAction.ShareFolders
                    Await EnsureFolderViewAsync()
                    If Not IsDisposed Then OnShareClicked(Me, EventArgs.Empty)
                Case OverviewAction.OpenFolders
                    Await EnsureFolderViewAsync()
                Case OverviewAction.SharingDetails
                    Dim st As WorkerStatus = Await ShareController.GetStatusAsync()
                    If IsDisposed Then Return
                    Using dlg As New Share_Status_Form(st)
                        dlg.ShowDialog(Me)
                    End Using
                Case OverviewAction.PortRepair
                    Await EnsureFolderViewAsync()
                    If Not IsDisposed AndAlso _stateRepairOffered Then OnStateLineClicked(Me, EventArgs.Empty)
                Case OverviewAction.NetworkSettings
                    OpenSettings(SettingsDestination.Manager, "network")
                Case OverviewAction.AccountSettings
                    OpenSettings(SettingsRoutes.Destination("exchange-account"), "exchange-account")
                Case OverviewAction.OpenLiveBroadcast
                    If OpenLiveBroadcastWindow IsNot Nothing Then OpenLiveBroadcastWindow.Invoke()
                Case OverviewAction.OpenStreamsBroadcasts
                    If OpenStreamsBroadcastsWindow IsNot Nothing Then
                        OpenStreamsBroadcastsWindow.Invoke()
                    Else
                        OnBroadcastsClicked(Me, EventArgs.Empty)
                    End If
                Case OverviewAction.OpenScheduled
                    OpenScheduledOperations()
                Case OverviewAction.ScheduledJournal
                    Using dialog As New Scheduled_History_Form(ScheduledHost.Engine)
                        dialog.ShowDialog(Me)
                    End Using
                Case OverviewAction.EnableAutostart
                    EnableAutostartFromOverview()
                Case OverviewAction.ResumeSchedule
                    ScheduledHost.Engine.Paused = False
                Case OverviewAction.ExchangeServerSettings
                    OpenSettings(SettingsDestination.ExchangeServer, "exchange")
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager overview: action " & action.ToString(), ex)
        End Try
        If Not IsDisposed AndAlso _view = MainView.Overview Then Await RefreshOverviewAsync()
    End Sub

    ''' <summary>The same write as the settings page's autostart box; a packaged install's startup task is the
    ''' system's to switch, so there the settings page opens instead.</summary>
    Private Sub EnableAutostartFromOverview()
        If AutostartManager.IsPackaged() Then
            OpenSettings(SettingsDestination.Manager, "startup")
            Return
        End If
        AutostartManager.SetEnabled(True)
        _settings.Load()
        _settings.AutostartEnabled = AutostartManager.IsEnabled()
        _settings.Save()
    End Sub

End Class
