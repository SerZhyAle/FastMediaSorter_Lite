Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading.Tasks

''' <summary>
''' The reads behind "Проверить, всё ли работает" (ticket FMSWIN-0379 P2): each source the overview already reads, in the
''' order of table 3.2, the slow ones off the UI thread with their own existing timeouts. It reads and nothing else: the
''' status read never spawns the worker (<see cref="ShareController.GetStatusAsync"/>), the firewall read is the
''' non-elevated <see cref="SharePortCheck.Run"/> (policy + a local connect), nothing elevates, opens a port or contacts
''' a third party. The verdicts are <see cref="DiagnosticsModel.Checks"/>'s.
'''
''' A part is complete once all its readings landed; the window shows only the lines of complete parts, so a line never
''' shows a half-read state. Background needs the scheduled operations (the logon start matters only when operations are
''' armed), so the operation list is read with it.
''' </summary>
Friend NotInheritable Class DiagnosticsRunner

    Friend ReadOnly Property Readings As New DiagnosticReadings()
    Friend ReadOnly Property Completed As New HashSet(Of DiagnosticPart)()
    ''' <summary>The status the run read (Nothing when the worker did not answer or was not asked); the window takes
    ''' the external address of the internet test from it.</summary>
    Friend Property Status As WorkerStatus

    ''' <summary>The lines of the parts read so far, in the model's order.</summary>
    Friend Function CompletedLines() As List(Of DiagnosticLine)
        Dim result As New List(Of DiagnosticLine)()
        For Each line As DiagnosticLine In DiagnosticsModel.Checks(Readings)
            If Completed.Contains(line.Part) Then result.Add(line)
        Next
        Return result
    End Function

    ''' <summary>Runs the reads. Call on the UI thread: the cheap reads run there (as the overview's do), the slow ones on
    ''' the pool, and <paramref name="onPart"/> is called back on the UI thread after each part.</summary>
    Friend Async Function RunAsync(onPart As Action) As Task
        Dim r As DiagnosticReadings = Readings
        r.SftpInstalled = WorkerProcess.IsAvailable()
        r.ScheduledInstalled = ScheduledHost.IsOffered()
        r.AccountOffered = ExchangeFeatures.IsEnabled()
        r.ExchangeServerInstalled = ExchangeProcess.IsAvailable()

        ' --- background (with the operation list it depends on) ---
        Dim scheduled As Boolean = r.ScheduledInstalled
        Dim back = Await Task.Run(Function() ReadBackground(scheduled))
        r.AutostartOn = back.Autostart
        r.PausedRead = back.Paused
        r.OperationsRead = back.Operations IsNot Nothing
        r.ArmedOperations = 0
        r.Operations.Clear()
        If back.Operations IsNot Nothing Then
            For Each op As ScheduledOperation In back.Operations
                If op Is Nothing Then Continue For
                If op.IsArmable Then r.ArmedOperations += 1
                Dim reason As String = OverviewState.FailureReason(op)
                r.Operations.Add(New DiagnosticOperationReading With {
                    .Name = If(op.Name, ""),
                    .LastRunFailed = reason IsNot Nothing,
                    .Reason = If(reason, ""),
                    .NeedsFileDo = op.Action = ScheduledAction.FillFreeSpace OrElse op.Action = ScheduledAction.Backup})
            Next
        End If
        Completed.Add(DiagnosticPart.Background)
        onPart?.Invoke()

        ' --- SFTP folders ---
        If r.SftpInstalled Then
            Await ReadSftpAsync(r)
            Completed.Add(DiagnosticPart.Sftp)
            onPart?.Invoke()
        End If

        ' --- scheduled operations: FileDO only when an operation needs it ---
        If r.ScheduledInstalled Then
            Dim needsFileDo As Boolean = False
            For Each op In r.Operations
                If op.NeedsFileDo Then needsFileDo = True
            Next
            If needsFileDo Then
                Try
                    r.FileDoPresent = Await Task.Run(Function() FileDoLocator.Find().Length > 0)
                Catch ex As Exception
                    AppFileLogger.LogException("Diagnostics: FileDO lookup", ex)
                End Try
            End If
            Completed.Add(DiagnosticPart.Schedules)
            onPart?.Invoke()
        End If

        ' --- exchange account: the live agent state the overview reads (Q379-6), no new request ---
        If r.AccountOffered Then
            Try
                Dim account As ExchangeDeviceStatus = ShareManagerObserve.CurrentExchangeStatus()
                r.AccountConfigured = account IsNot Nothing AndAlso account.Configured
                If account IsNot Nothing Then r.AccountState = account.State
            Catch ex As Exception
                AppFileLogger.LogException("Diagnostics: exchange account state", ex)
            End Try
            Completed.Add(DiagnosticPart.ExchangeAccount)
            onPart?.Invoke()
        End If

        ' --- the local exchange server: the tray's read ---
        If r.ExchangeServerInstalled Then
            r.ExchangeServerKind = Await Task.Run(Function() ReadExchangeKind())
            Completed.Add(DiagnosticPart.ExchangeServer)
            onPart?.Invoke()
        End If
    End Function

    Private Async Function ReadSftpAsync(r As DiagnosticReadings) As Task
        r.ServerFeaturesOn = ServerFeatures.IsEnabled()
        If Not r.ServerFeaturesOn Then Return
        Dim st As WorkerStatus = Nothing
        Try
            ' Read only: GetStatusAsync never ensures or spawns a worker.
            st = Await ShareController.GetStatusAsync()
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: status read", ex)
        End Try
        Status = st
        r.WorkerAvailable = r.SftpInstalled
        r.WorkerAnswered = st IsNot Nothing
        If st Is Nothing Then
            ' The sentence for a worker that refused or holds the pipe; "" when it simply is not running.
            Try
                r.Refusal = If(ShareController.RefusalMessage(), "")
            Catch ex As Exception
                AppFileLogger.LogException("Diagnostics: refusal read", ex)
            End Try
            Return
        End If
        r.SftpRunning = st.Running
        r.Port = If(st.Running, st.ListenPort, If(st.DesiredPort > 0, st.DesiredPort, st.ListenPort))
        r.PortWarning = If(ShareController.PortWarning(st), "")
        If st.Running AndAlso st.ListenPort > 0 Then
            Dim port As Integer = st.ListenPort
            Dim verdict As PortVerdict = SharePortCheck.VerdictFor(port)
            If verdict = PortVerdict.NotChecked Then
                Dim lan As String = If(st.Reachability IsNot Nothing, If(st.Reachability.LanAddress, ""), "")
                Try
                    Dim result As PortCheckResult = Await Task.Run(Function() SharePortCheck.Run(port, lan))
                    If result IsNot Nothing Then verdict = result.Verdict
                Catch ex As Exception
                    AppFileLogger.LogException("Diagnostics: port check", ex)
                End Try
            End If
            r.PortVerdict = verdict
        End If
    End Function

    Private NotInheritable Class BackgroundRead
        Friend Autostart As Boolean?
        Friend Paused As Boolean?
        Friend Operations As List(Of ScheduledOperation)
    End Class

    Private Shared Function ReadBackground(scheduledInstalled As Boolean) As BackgroundRead
        Dim result As New BackgroundRead()
        Try
            result.Autostart = AutostartManager.IsEnabled()
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: autostart", ex)
        End Try
        If scheduledInstalled Then
            Try
                result.Paused = ScheduledSettings.Paused
            Catch ex As Exception
                AppFileLogger.LogException("Diagnostics: schedule paused", ex)
            End Try
            Try
                result.Operations = New ScheduledStore(ScheduledStore.DefaultFolder()).LoadAll()
            Catch ex As Exception
                AppFileLogger.LogException("Diagnostics: scheduled operations", ex)
            End Try
        Else
            ' No scheduler: nothing can be armed, so the empty list is the reading.
            result.Operations = New List(Of ScheduledOperation)()
        End If
        Return result
    End Function

    Private Shared Function ReadExchangeKind() As ExchangeRunKind
        Try
            Dim serviceExists As Boolean = ExchangeService.Exists()
            Dim state As ServiceControl.ServiceState = If(serviceExists, ExchangeService.QueryState(), ServiceControl.ServiceState.NotInstalled)
            Return ExchangeText.TrayKind(ExchangeProcess.RunningPid() > 0, serviceExists, state)
        Catch ex As Exception
            AppFileLogger.LogException("Diagnostics: exchange server state", ex)
            Return ExchangeRunKind.Unreadable
        End Try
    End Function

End Class
