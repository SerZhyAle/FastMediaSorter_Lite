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

    Friend Async Function RunAsync(session As IShellSession, ct As CancellationToken,
                                   Optional portOverride As Integer = 0,
                                   Optional confirm As Func(Of String, Boolean) = Nothing) As Task(Of Boolean)
        Dim port As Integer = If(portOverride > 0, portOverride, ManagerSnapshotService.Instance.Current.Counters.Port)
        If port <= 0 Then Return False
        If Interlocked.CompareExchange(_running, 1, 0) <> 0 Then Return False

        Dim ok As Boolean = False
        Try
            Dim repair As New FirewallRepair()
            Dim service As Boolean = repair.IsServiceHost
            Dim question As String = FirewallRepair.QuestionFor(service, port).Message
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
            Dim outcome As FirewallRepairOutcome =
                Await Task.Run(Function() repair.Run(service), ct).ConfigureAwait(False)
            ok = outcome.Kind = FirewallRepairKind.Done
            ' This surface says every ending, a refused prompt included.
            session?.Notify(outcome.Text, Not ok)
            SharePortCheck.Invalidate()
            Await ManagerSnapshotService.Instance.RefreshLocalAsync(ct).ConfigureAwait(False)
            Return ok
        Finally
            Interlocked.Exchange(_running, 0)
        End Try
    End Function

End Module
