Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Public NotInheritable Class MainWindow
    Private ReadOnly _settingsWindows As New Dictionary(Of SettingsDestination, Share_Settings_Form)()
    Private _settingsRefreshRunning As Boolean
    Private _settingsRefreshPending As Boolean

    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property OpenOverviewWindow As Action

    Friend Sub HideOwnedViewsForOverview()
        For Each window In OwnedForms
            If window.Visible AndAlso (TypeOf window Is Share_Settings_Form OrElse TypeOf window Is Scheduled_Manager_Form) Then
                window.Hide()
            End If
        Next
    End Sub

    Friend Sub OpenSettings(destination As SettingsDestination, Optional page As String = "", Optional folder As String = "")
        If IsDisposed OrElse Disposing Then Return
        ' The opt-in FMS_UI_TIMING=1 line (L0326, WINDOWS-UI sections 5 and 9): from the request to the first idle moment
        ' after the window is shown (0 when the switch is off).
        Dim started As Long = UiTiming.Begin()
        ' Availability belongs to the component that owns the page: a deep link to an SFTP page of a Manager window whose
        ' component is not installed is refused here and never opens an empty group (253 R-4).
        Dim exchangeInstalled As Boolean = ExchangeProcess.IsAvailable()
        Dim installed As Boolean = If(page.Length = 0, SettingsRoutes.Available(destination, exchangeInstalled),
            SettingsRoutes.Owns(destination, page) AndAlso
            SettingsRoutes.PageAvailable(page, WorkerProcess.IsAvailable(), exchangeInstalled, ScheduledHost.IsOffered()))
        If Not installed Then
            ManagerBox.Show(Me, Localization.T("Компонент недоступен. Проверьте установку приложения."),
                ProductNames.ShareManager, MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        ' The monitor the request came from, read before anything is shown: a window shown below becomes the active form and
        ' would otherwise answer for itself (FMSWIN-0378, a rail action opens the other window on the requesting monitor).
        Dim requestingArea As Rectangle = RequestingWorkingArea()
        Dim window As Share_Settings_Form = Nothing
        Dim reused As Boolean = True
        If Not _settingsWindows.TryGetValue(destination, window) OrElse window.IsDisposed Then
            reused = False
            window = New Share_Settings_Form(_status, destination)
            _settingsWindows(destination) = window
            If destination = SettingsDestination.Manager Then _settingsWindow = window
            AddHandler window.NavigateRequested, Sub(target) OpenSettings(target)
            AddHandler window.OverviewRequested, Sub() OpenOverviewWindow?.Invoke()
            AddHandler window.SettingsChanged, AddressOf OnSettingsStateChanged
            AddHandler window.FormClosed, AddressOf OnSettingsClosed
            ' A hidden main window must remain alive while its independent settings are open.
        End If
        If page.Length > 0 Then window.SelectPage(page)
        If page = "scheduled" AndAlso folder.Length > 0 Then window.FocusScheduledPage(folder)
        ' A new window is timed to its Shown event; a window that was already open raises none, so it is timed from here.
        If reused Then UiTiming.CompleteAtIdle("Share_Settings_Form", UiTimingKind.Dialog, started) Else UiTiming.WatchWindow(window, started)
        If Not window.Visible Then window.Show(Me)
        ThemeService.Attach(window)
        If window.WindowState = FormWindowState.Minimized Then window.WindowState = FormWindowState.Normal
        ' Every window, the one opened just now included: a window restored to its own monitor still opens where the user asked.
        BringToRequestingMonitor(window, requestingArea)
        window.BringToFront()
        window.Activate()
    End Sub

    ''' <summary>Opens <paramref name="page"/> and reveals the row named <paramref name="rowName"/> on it (the deep link of
    ''' FMSWIN-0379, through <see cref="Share_Settings_Form.RevealSettingsRow"/>). When the row is not there the page stays
    ''' selected, which is what <see cref="OpenSettings"/> alone does.</summary>
    Friend Sub OpenSettingsAt(destination As SettingsDestination, page As String, rowName As String)
        OpenSettings(destination, page)
        Dim window As Share_Settings_Form = Nothing
        If Not _settingsWindows.TryGetValue(destination, window) OrElse window Is Nothing OrElse window.IsDisposed Then Return
        If Not window.RevealSettingsRow(page, rowName) Then
            AppFileLogger.LogStamped("Settings: no row '" & rowName & "' on page '" & page & "'; the page stays selected")
        End If
    End Sub

    ''' <summary>The working area of the monitor the user works on: the one of this program's window that has the focus (a click
    ''' inside this program, a rail action of another settings window), otherwise the one under the pointer (the tray, a hotkey).</summary>
    Private Function RequestingWorkingArea() As Rectangle
        Try
            Dim active As Form = Form.ActiveForm
            Return If(active IsNot Nothing AndAlso Not active.IsDisposed,
                      Screen.FromControl(active).WorkingArea,
                      Screen.FromPoint(Cursor.Position).WorkingArea)
        Catch ex As Exception
            AppFileLogger.LogException("Settings: read the requesting monitor", ex)
            Return Rectangle.Empty
        End Try
    End Function

    ''' <summary>
    ''' APP-SETTINGS rule 1: a settings window is brought to the monitor the user is working on (<see cref="RequestingWorkingArea"/>,
    ''' read before the window is shown). A window already on that monitor keeps its place; a maximized one is left alone. The
    ''' arithmetic is <see cref="ManagerPlacement.ForRequestingMonitor"/>, held without a display.
    ''' </summary>
    Private Sub BringToRequestingMonitor(window As Share_Settings_Form, area As Rectangle)
        Try
            If area.IsEmpty OrElse window.IsDisposed OrElse window.WindowState <> FormWindowState.Normal Then Return
            Dim target As Rectangle = ManagerPlacement.ForRequestingMonitor(window.Bounds, area)
            If target <> window.Bounds Then window.Bounds = target
        Catch ex As Exception
            AppFileLogger.LogException("Settings: move to the requesting monitor", ex)
        End Try
    End Sub

    Private Async Sub OnSettingsStateChanged(destination As SettingsDestination)
        _settingsRefreshPending = True
        If _settingsRefreshRunning Then Return
        _settingsRefreshRunning = True
        Try
            While _settingsRefreshPending AndAlso Not IsDisposed
                _settingsRefreshPending = False
                LoadLocalState()
                ' Read only: GetStatusAsync never ensures/spawns a worker.
                If ServerFeatures.IsEnabled() AndAlso WorkerProcess.IsAvailable() Then
                    _status = Await ShareController.GetStatusAsync()
                End If
                If IsDisposed OrElse Disposing Then Return
                ApplyGate()
                ApplyStatusToUi()
            End While
        Catch ex As Exception
            AppFileLogger.LogException("Settings: refresh manager", ex)
        Finally
            _settingsRefreshRunning = False
        End Try
    End Sub

    Private Async Sub OnSettingsClosed(sender As Object, e As FormClosedEventArgs)
        Dim window = DirectCast(sender, Share_Settings_Form)
        _settingsWindows.Remove(window.Destination)
        If window Is _settingsWindow Then _settingsWindow = Nothing
        RemoveHandler window.SettingsChanged, AddressOf OnSettingsStateChanged
        OnSettingsStateChanged(window.Destination)
        If IsDisposed OrElse Disposing Then Return
        If window.ResourceAddRequested Then Await OpenResourceAddAsync(Me, ResourceAddEntry.Exchange)
        If window.ReplayManagerRequested Then Await ReplayManagerWelcomeAsync()
        If window.ReplayExchangeRequested Then Await Server_Welcome_Form.ReplayExchangeAsync(Me)
    End Sub
End Class
