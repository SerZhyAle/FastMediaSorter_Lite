Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' The sharing port's self-check on the main window (ticket FMSWIN-0372). The state line used to turn
''' green from the worker's own answer while the Windows Firewall dropped every connection from the
''' network. <see cref="SharePortCheck"/> answers open / blocked / could not check / not listening off
''' the UI thread; the state line is green only on "open", every other answer is an attention line, and
''' "blocked" offers the repair on a click: one confirmation, then one UAC prompt.
''' </summary>
Partial Public NotInheritable Class MainWindow

    ''' <summary>A check re-runs at most this often while nothing it depends on changed.</summary>
    Private Shared ReadOnly PortCheckInterval As TimeSpan = TimeSpan.FromSeconds(30)

    Private _portCheck As Task
    Private _portCheckKey As String = ""
    Private _portCheckAt As DateTime = DateTime.MinValue
    Private _stateRepairOffered As Boolean
    Private _portRepairRunning As Boolean

    Private Function CurrentListenPort() As Integer
        Return If(_status IsNot Nothing AndAlso _status.Running, _status.ListenPort, 0)
    End Function

    ''' <summary>The fresh verdict for the port the worker listens on; NotChecked while none.</summary>
    Private Function CurrentPortVerdict() As PortVerdict
        Dim port As Integer = CurrentListenPort()
        If port <= 0 Then Return PortVerdict.NotChecked
        Return SharePortCheck.VerdictFor(port)
    End Function

    ''' <summary>The attention line for a verdict that is not "open"; "" for open and not yet checked.</summary>
    Private Shared Function PortCheckWarning(verdict As PortVerdict, port As Integer) As String
        Select Case verdict
            Case PortVerdict.Blocked
                Return Localization.TF("Брандмауэр Windows закрывает порт {0} - телефоны не подключатся. Нажмите здесь, чтобы открыть порт.", port)
            Case PortVerdict.Unknown
                Return Localization.TF("Раздача запущена на порту {0}, но проверить брандмауэр Windows не удалось - проверьте подключение с телефона.", port)
            Case PortVerdict.NotListening
                Return Localization.TF("Раздача запущена, но порт {0} не принимает подключения на этом ПК.", port)
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>Coalesced like the folder-access walk: one check at a time, re-run when the port, the
    ''' hosting mode or the program changed, else at most every <see cref="PortCheckInterval"/>.</summary>
    Private Function RefreshPortCheckAsync(running As Boolean, Optional force As Boolean = False) As Task
        If Not running Then
            SharePortCheck.Invalidate()
            _portCheckKey = ""
            Return Task.CompletedTask
        End If
        If _portCheck IsNot Nothing AndAlso Not _portCheck.IsCompleted Then Return _portCheck
        Dim port As Integer = CurrentListenPort()
        Dim key As String = port.ToString(System.Globalization.CultureInfo.InvariantCulture) & "|" & ServerFeatures.HostMode().ToString()
        Dim fresh As Boolean = String.Equals(key, _portCheckKey, StringComparison.Ordinal) AndAlso
                               DateTime.UtcNow - _portCheckAt < PortCheckInterval AndAlso
                               SharePortCheck.VerdictFor(port) = PortVerdict.Open
        ' Only "open" is held for the interval: any other answer is checked again on the next
        ' status tick, so a repair or a service that finished starting shows within seconds.
        If fresh AndAlso Not force Then Return Task.CompletedTask
        _portCheckKey = key
        _portCheckAt = DateTime.UtcNow
        _portCheck = RefreshPortCheckCoreAsync(port)
        Return _portCheck
    End Function

    Private Async Function RefreshPortCheckCoreAsync(port As Integer) As Task
        Dim lan As String = If(_status IsNot Nothing AndAlso _status.Reachability IsNot Nothing,
                               If(_status.Reachability.LanAddress, ""), "")
        Dim before As PortVerdict = SharePortCheck.VerdictFor(port)
        Try
            Await Task.Run(Function() SharePortCheck.Run(port, lan))
        Catch ex As Exception
            AppFileLogger.LogException("Port check", ex)
            Return
        End Try
        If IsDisposed OrElse Disposing Then Return
        ' The share may have moved on while the check was out: a stale port is not painted.
        If CurrentListenPort() <> port Then Return
        If SharePortCheck.VerdictFor(port) = before AndAlso before <> PortVerdict.NotChecked Then Return
        Dim running As Boolean = _status IsNot Nothing AndAlso _status.Running
        UpdateStateLine(running)
        UpdateAccessSummary(running)
        UpdateSectionSummaries(running)
    End Function

    Private Sub SetStateRepairOffered(value As Boolean)
        _stateRepairOffered = value
        Dim pointer As Cursor = If(value, Cursors.Hand, Cursors.Default)
        If lblState IsNot Nothing Then lblState.Cursor = pointer
        If lblStateDot IsNot Nothing Then lblStateDot.Cursor = pointer
    End Sub

    ''' <summary>The repair behind the "blocked" state line. Service hosting: the service helper's
    ''' "repair" (re-stages the worker, re-registers the service, re-creates the rule for the staged
    ''' program, restarts the service). Per-user hosting: the opt-in helper (the rule for the bundled
    ''' worker). Either is one confirmation here and one UAC prompt from Windows.</summary>
    Private Async Sub OnStateLineClicked(sender As Object, e As EventArgs)
        If Not _stateRepairOffered OrElse _portRepairRunning OrElse _busy Then Return
        Dim port As Integer = CurrentListenPort()
        If port <= 0 Then Return
        Dim service As Boolean = ServerFeatures.IsSystemServiceHost()
        Dim question As String = If(service,
            Localization.TF("Восстановить регистрацию службы раздачи и правило брандмауэра для порта {0}? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора.", port),
            Localization.TF("Открыть порт {0} в брандмауэре Windows для программы раздачи? Windows попросит подтверждения администратора.", port))
        If ManagerBox.Show(Me, question, ProductNames.ShareManager, MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return

        _portRepairRunning = True
        Dim ok As Boolean = False
        ' APP-BEHAVIOUR rule 3: the window says what it waits for while the helper runs.
        SetHint(HostingText.ManageWorking())
        Try
            If service Then
                Dim res As ServiceControl.ManageResult =
                    Await Task.Run(Function() ServiceControl.Manage(ServiceControl.ManageAction.Repair))
                ok = res = ServiceControl.ManageResult.Succeeded
                If Not ok AndAlso Not IsDisposed Then SetHint(HostingText.ManageResultLine(res))
                If ok Then ServerFeatures.RefreshHostMode()
            Else
                Dim res As ServerFeatures.EnableResult = Await Task.Run(Function() ServerFeatures.EnableViaElevation())
                ok = res = ServerFeatures.EnableResult.Enabled
                If Not ok AndAlso Not IsDisposed Then
                    SetHint(If(res = ServerFeatures.EnableResult.Declined,
                               HostingText.ManageResultLine(ServiceControl.ManageResult.Declined),
                               Localization.T("Не удалось открыть порт в брандмауэре Windows.")))
                End If
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Port check: repair", ex)
            If Not IsDisposed Then SetHint(Localization.T("Не удалось открыть порт в брандмауэре Windows."))
        Finally
            _portRepairRunning = False
        End Try
        If IsDisposed OrElse Disposing Then Return
        If ok Then SetHint(HostingText.ManageResultLine(ServiceControl.ManageResult.Succeeded))
        ' Judge again from scratch: the answer before the repair must not stand.
        SharePortCheck.Invalidate()
        Dim running As Boolean = _status IsNot Nothing AndAlso _status.Running
        UpdateStateLine(running)
        Await RefreshPortCheckAsync(running, force:=True)
    End Sub

End Class
