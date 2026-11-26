Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The overview's foot (ticket FMSWIN-0379 P2, Q379-1 and Q379-4): "Что вы хотите сделать?.." opens a drop-down of the
''' tasks of table 3.1 and "Проверить, всё ли работает" opens the diagnostics window (one per main window). Every task
''' and every action of a diagnostics line goes to an entry point that already exists; nothing here is a second
''' implementation of a flow.
''' </summary>
Partial Public NotInheritable Class MainWindow

    Private _diagnostics As Diagnostics_Form
    ''' <summary>The inputs of the last overview render: the task list is built from them.</summary>
    Private _lastOverviewInputs As OverviewInputs

    ' --- the diagnostics window ------------------------------------------------------------------------

    ''' <summary>Opens the diagnostics window, or raises the one that is open. A new window runs the checks at once;
    ''' <paramref name="focusPart"/> scrolls to that part once the lines are there.</summary>
    Friend Sub OpenDiagnostics(Optional focusPart As DiagnosticPart? = Nothing)
        If IsDisposed OrElse Disposing Then Return
        Dim created As Boolean = False
        If _diagnostics Is Nothing OrElse _diagnostics.IsDisposed Then
            Dim window As New Diagnostics_Form()
            AddHandler window.ActionRequested, AddressOf OnDiagnosticAction
            AddHandler window.FormClosed, Sub()
                                              If _diagnostics Is window Then _diagnostics = Nothing
                                          End Sub
            _diagnostics = window
            created = True
        End If
        If focusPart.HasValue Then _diagnostics.FocusPartAfterRun(focusPart.Value)
        If Not _diagnostics.Visible Then _diagnostics.Show(Me)
        ThemeService.Attach(_diagnostics)
        If _diagnostics.WindowState = FormWindowState.Minimized Then _diagnostics.WindowState = FormWindowState.Normal
        _diagnostics.BringToFront()
        _diagnostics.Activate()
        If created Then _diagnostics.StartRun()
    End Sub

    ''' <summary>A line's action: the same entry points the overview cards, the folder view and the settings use.</summary>
    Private Async Sub OnDiagnosticAction(line As DiagnosticLine)
        If IsDisposed OrElse _busy OrElse line Is Nothing Then Return
        Dim dialogOwner As IWin32Window = If(_diagnostics IsNot Nothing AndAlso Not _diagnostics.IsDisposed, CType(_diagnostics, IWin32Window), Me)
        Dim runAgain As Boolean = False
        Try
            Select Case line.Action
                Case DiagnosticAction.EnableAutostart
                    If AutostartManager.IsPackaged() Then
                        OpenSettingsAt(SettingsDestination.Manager, "startup", "chkAutostart")
                    Else
                        EnableAutostartFromOverview()
                        runAgain = True
                    End If
                Case DiagnosticAction.EnableServerFeatures
                    OnEnableServer(Me, EventArgs.Empty)
                    runAgain = True
                Case DiagnosticAction.WorkerDetails
                    ManagerBox.Show(dialogOwner, line.Reason, ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Case DiagnosticAction.RevealNetworkPort
                    OpenSettingsAt(SettingsDestination.Manager, "network", "numPort")
                Case DiagnosticAction.PortRepair
                    Await EnsureFolderViewAsync()
                    If Not IsDisposed AndAlso _stateRepairOffered Then OnStateLineClicked(Me, EventArgs.Empty)
                Case DiagnosticAction.InternetInstructions
                    Dim st As WorkerStatus = If(_status, If(_diagnostics IsNot Nothing, _diagnostics.LastStatus, Nothing))
                    Using dlg As New InternetAccessForm(st)
                        dlg.ShowDialog(dialogOwner)
                    End Using
                Case DiagnosticAction.ResumeSchedule
                    ScheduledHost.Engine.Paused = False
                    runAgain = True
                Case DiagnosticAction.ScheduledJournal
                    Using dialog As New Scheduled_History_Form(ScheduledHost.Engine)
                        dialog.ShowDialog(dialogOwner)
                    End Using
                Case DiagnosticAction.RevealScheduled
                    OpenScheduledOperations()
                Case DiagnosticAction.RevealAccount
                    OpenSettings(SettingsRoutes.Destination("exchange-account"), "exchange-account")
                Case DiagnosticAction.RevealExchangeService
                    OpenSettingsAt(SettingsDestination.ExchangeServer, "exchange", "exchangeServiceTitle")
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager diagnostics: action " & line.Action.ToString(), ex)
        End Try
        If IsDisposed Then Return
        If runAgain AndAlso _diagnostics IsNot Nothing AndAlso Not _diagnostics.IsDisposed Then _diagnostics.StartRun()
        If _view = MainView.Overview Then Await RefreshOverviewAsync()
    End Sub

    ' --- the overview foot -----------------------------------------------------------------------------

    Private Function TaskInputs() As DiagnosticTaskInputs
        Dim inputs As OverviewInputs = _lastOverviewInputs
        If inputs Is Nothing Then Return New DiagnosticTaskInputs()
        Return New DiagnosticTaskInputs With {
            .SftpInstalled = inputs.SftpInstalled,
            .ScheduledInstalled = inputs.ScheduledInstalled,
            .AccountOffered = inputs.AccountOffered,
            .ExchangeServerInstalled = inputs.ExchangeServerInstalled,
            .LiveOffered = inputs.LiveOffered}
    End Function

    ''' <summary>The foot row of the overview: the task drop-down (only when there is a task) and the checks.</summary>
    Private Function BuildOverviewFoot() As Control
        Dim foot As New FlowLayoutPanel With {.Name = "overviewFoot", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .WrapContents = True, .Dock = DockStyle.Fill, .Margin = New Padding(0, 12, 0, 0)}
        If DiagnosticsModel.Tasks(TaskInputs()).Count > 0 Then
            Dim tasks As New Button With {.Name = "overviewTasks", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
                .Text = Localization.T("Что вы хотите сделать?.."), .Padding = New Padding(8, 2, 8, 2), .Margin = New Padding(0, 0, 6, 0)}
            ButtonGlyphs.Apply(tasks, "nav.forward")
            AddHandler tasks.Click, Sub() ShowTaskMenu(tasks)
            foot.Controls.Add(tasks)
        End If
        Dim check As New Button With {.Name = "overviewDiagnostics", .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .Text = Localization.T("Проверить, всё ли работает"), .Padding = New Padding(8, 2, 8, 2), .Margin = New Padding(0, 0, 6, 0)}
        ButtonGlyphs.Apply(check, "action.run")
        AddHandler check.Click, Sub()
                                    If IsDisposed OrElse _busy Then Return
                                    OpenDiagnostics()
                                End Sub
        foot.Controls.Add(check)
        Return foot
    End Function

    Private Sub ShowTaskMenu(anchor As Button)
        If IsDisposed OrElse _busy Then Return
        Dim menu As New ContextMenuStrip() With {.RightToLeft = If(Localization.IsRightToLeft(), RightToLeft.Yes, RightToLeft.No)}
        For Each entry As DiagnosticTask In DiagnosticsModel.Tasks(TaskInputs())
            Dim kind As DiagnosticTaskKind = entry.Kind
            If kind = DiagnosticTaskKind.ReplaySetup Then
                Dim replay As ToolStripMenuItem = ReplayMenuItem(entry.Caption)
                If replay IsNot Nothing Then menu.Items.Add(replay)
            Else
                menu.Items.Add(entry.Caption, Nothing, Sub() OnDiagnosticTask(kind))
            End If
        Next
        If menu.Items.Count = 0 Then
            menu.Dispose()
            Return
        End If
        AddHandler menu.Closed, Sub()
                                    Dim sync = Threading.SynchronizationContext.Current
                                    If sync IsNot Nothing Then sync.Post(Sub() menu.Dispose(), Nothing)
                                End Sub
        menu.Show(anchor, New Point(0, anchor.Height))
    End Sub

    ''' <summary>The welcome replay menu of the settings' startup page, as a submenu: each replay only when its part is
    ''' installed. Nothing when neither is.</summary>
    Private Function ReplayMenuItem(caption As String) As ToolStripMenuItem
        Dim sharingInstalled As Boolean = WorkerProcess.IsAvailable()
        Dim exchangeInstalled As Boolean = ExchangeFirstRunModel.GateOpen() AndAlso ExchangeProcess.IsAvailable()
        If Not sharingInstalled AndAlso Not exchangeInstalled Then Return Nothing
        Dim item As New ToolStripMenuItem(caption)
        If sharingInstalled Then
            item.DropDownItems.Add(Localization.T("Повторить настройку папок"), Nothing,
                Async Sub(sender As Object, e As EventArgs)
                    Try
                        Await ReplayManagerWelcomeAsync()
                    Catch ex As Exception
                        AppFileLogger.LogException("Share Manager tasks: replay the folder setup", ex)
                    End Try
                End Sub)
        End If
        If exchangeInstalled Then
            item.DropDownItems.Add(Localization.T("Повторить настройку сервера обмена"), Nothing,
                Async Sub(sender As Object, e As EventArgs)
                    Try
                        Await Server_Welcome_Form.ReplayExchangeAsync(Me)
                    Catch ex As Exception
                        AppFileLogger.LogException("Share Manager tasks: replay the exchange server setup", ex)
                    End Try
                End Sub)
        End If
        Return item
    End Function

    ''' <summary>A task of table 3.1: each starts a flow that already exists.</summary>
    Private Async Sub OnDiagnosticTask(kind As DiagnosticTaskKind)
        If IsDisposed OrElse _busy Then Return
        Try
            Select Case kind
                Case DiagnosticTaskKind.OpenFolderOnPhone
                    If Not ServerFeatures.IsEnabled() Then
                        ' The folders cannot reach a phone before the server features are on: the overview's own first step.
                        OnEnableServer(Me, EventArgs.Empty)
                    Else
                        Await EnsureFolderViewAsync()
                        If IsDisposed Then Return
                        Dim st As WorkerStatus = _status
                        Dim folderCount As Integer = If(st IsNot Nothing AndAlso st.Roots IsNot Nothing, st.Roots.Count, 0)
                        If st IsNot Nothing AndAlso st.Running AndAlso folderCount = 0 Then
                            ' No folder yet: the guided add flow, from the step that picks a folder.
                            Await OpenResourceAddAsync(Me, ResourceAddEntry.EmptyList)
                        Else
                            ' The package wizard; it says "start the server first" when the server is not running.
                            OnShareClicked(Me, EventArgs.Empty)
                        End If
                    End If
                Case DiagnosticTaskKind.ScheduleFolder
                    OpenScheduledOperations()
                Case DiagnosticTaskKind.ConnectToExchange
                    OpenSettings(SettingsRoutes.Destination("exchange-account"), "exchange-account")
                Case DiagnosticTaskKind.SetUpExchangeServer
                    Using dlg As New Exchange_Server_Wizard_Form()
                        dlg.ShowDialog(Me)
                    End Using
                Case DiagnosticTaskKind.Broadcast
                    If OpenLiveBroadcastWindow IsNot Nothing Then OpenLiveBroadcastWindow.Invoke()
                Case DiagnosticTaskKind.PhoneCannotConnect
                    OpenDiagnostics(DiagnosticPart.Sftp)
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Share Manager tasks: " & kind.ToString(), ex)
        End Try
        If Not IsDisposed AndAlso _view = MainView.Overview Then Await RefreshOverviewAsync()
    End Sub

End Class
