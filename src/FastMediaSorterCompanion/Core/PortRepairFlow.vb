Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Elevated firewall/service port repair moved out of <c>MainWindow.OnStateLineClicked</c>
''' (spec 10-A2 M6, share-companion rule "Every firewall delete names a program").
''' </summary>
Friend Module PortRepairFlow

    Private _running As Integer

    Friend Function QuestionText(serviceHost As Boolean, port As Integer) As String
        Return If(serviceHost,
            Localization.TF("Восстановить регистрацию службы раздачи и правило брандмауэра для порта {0}? Служба перезапустится, раздача прервётся на несколько секунд. Windows попросит подтверждения администратора.", port),
            Localization.TF("Открыть порт {0} в брандмауэре Windows для программы раздачи? Windows попросит подтверждения администратора.", port))
    End Function

    Friend Async Function RunAsync(session As IShellSession, ct As CancellationToken,
                                   Optional portOverride As Integer = 0,
                                   Optional confirm As Func(Of String, Boolean) = Nothing) As Task(Of Boolean)
        Dim port As Integer = If(portOverride > 0, portOverride, ManagerSnapshotService.Instance.Current.Counters.Port)
        If port <= 0 Then Return False
        If Interlocked.CompareExchange(_running, 1, 0) <> 0 Then Return False

        Dim ok As Boolean = False
        Try
            Dim service As Boolean = ServerFeatures.IsSystemServiceHost()
            Dim question As String = QuestionText(service, port)
            Dim approved As Boolean
            If confirm IsNot Nothing Then
                approved = confirm(question)
            ElseIf ShellActions.ConfirmPortRepair IsNot Nothing Then
                approved = ShellActions.ConfirmPortRepair(If(session IsNot Nothing, session.OwnerHandle, IntPtr.Zero), question)
            Else
                ' No surface can ask: the elevated repair never runs without the product's own question.
                AppFileLogger.WriteLine("Port check: repair not started - no confirmation host")
                approved = False
            End If
            If Not approved Then Return False

            session?.Notify(HostingText.ManageWorking(), False)
            Try
                If service Then
                    Dim res As ServiceControl.ManageResult =
                        Await Task.Run(Function() ServiceControl.Manage(ServiceControl.ManageAction.Repair), ct).ConfigureAwait(False)
                    ok = res = ServiceControl.ManageResult.Succeeded
                    If Not ok Then session?.Notify(HostingText.ManageResultLine(res), True)
                    If ok Then ServerFeatures.RefreshHostMode()
                Else
                    Dim res As ServerFeatures.EnableResult =
                        Await Task.Run(Function() ServerFeatures.EnableViaElevation(), ct).ConfigureAwait(False)
                    ok = res = ServerFeatures.EnableResult.Enabled
                    If Not ok Then
                        session?.Notify(If(res = ServerFeatures.EnableResult.Declined,
                                           HostingText.ManageResultLine(ServiceControl.ManageResult.Declined),
                                           Localization.T("Не удалось открыть порт в брандмауэре Windows.")), True)
                    End If
                End If
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                AppFileLogger.LogException("Port check: repair", ex)
                session?.Notify(Localization.T("Не удалось открыть порт в брандмауэре Windows."), True)
            End Try

            If ok Then session?.Notify(HostingText.ManageResultLine(ServiceControl.ManageResult.Succeeded), False)
            SharePortCheck.Invalidate()
            Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)
            Return ok
        Finally
            Interlocked.Exchange(_running, 0)
        End Try
    End Function

End Module
