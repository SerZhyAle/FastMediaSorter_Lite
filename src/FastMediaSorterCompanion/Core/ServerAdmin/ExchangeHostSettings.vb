Option Strict On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The draft set "host" of the exchange server window: keep awake, log days, most accounts. FMSWIN-0393 stage 15-A1.</summary>
Friend NotInheritable Class ExchangeHostSettings
    Friend Property BaselineAwake As Boolean
    Friend Property BaselineDays As Integer = 31          ' 1 .. 36500
    Friend Property BaselineMaxAccounts As Integer = 10   ' 1 .. 1000

    ''' <summary>Takes the baselines from the report (the caller calls it only while nothing is pending).</summary>
    Friend Sub TakeBaseline(report As ExchangeProcess.InspectReport)
        If report Is Nothing Then Return
        BaselineAwake = report.KeepAwake
        BaselineDays = Math.Max(1, Math.Min(36500, report.LogRetentionDays))
        BaselineMaxAccounts = Math.Max(1, Math.Min(1000, report.MaxAccounts))
    End Sub

    Friend Function IsPending(awake As Boolean, days As Integer, maxAccounts As Integer) As Boolean
        Return awake <> BaselineAwake OrElse days <> BaselineDays OrElse maxAccounts <> BaselineMaxAccounts
    End Function

    ''' <summary>Awake and days through ExchangeAdmin "host.settings" when a server runs, else ExchangeProcess.SetKeepAwake /
    ''' SetLogRetention; then SetMaxAccounts when it changed. A cap that fails makes the whole result fail.</summary>
    Friend Async Function ApplyAsync(awake As Boolean, days As Integer, maxAccounts As Integer,
                                     ct As CancellationToken) As Task(Of ServerActionResult)
        Dim outcome As ExchangeProcess.ConfigOutcome
        If ExchangeAdmin.ServiceDataDir().Length > 0 OrElse ExchangeProcess.RunningPid() > 0 Then
            Dim request As New ExchangeAdminRequest("host.settings") With {.KeepAwake = awake, .LogRetentionDays = days}
            Dim reply As ExchangeAdminReply = Await ExchangeAdmin.SendAsync(request, ct)
            outcome = If(reply.Ok, ExchangeProcess.ConfigOutcome.Saved, ExchangeProcess.ConfigOutcome.Failed)
            If reply.Ok Then
                BaselineAwake = awake
                BaselineDays = days
            End If
        Else
            outcome = Await Task.Run(Function() ExchangeProcess.SetKeepAwake(awake))
            If outcome = ExchangeProcess.ConfigOutcome.Saved Then
                BaselineAwake = awake
                outcome = Await Task.Run(Function() ExchangeProcess.SetLogRetention(days))
                If outcome = ExchangeProcess.ConfigOutcome.Saved Then BaselineDays = days
            End If
        End If
        ' the cap on accounts is a third setting of the same button: when it is the one that fails the result says so
        If outcome = ExchangeProcess.ConfigOutcome.Saved AndAlso maxAccounts <> BaselineMaxAccounts Then
            Dim accOutcome As ExchangeProcess.ConfigOutcome = Await Task.Run(Function() ExchangeProcess.SetMaxAccounts(maxAccounts))
            If accOutcome = ExchangeProcess.ConfigOutcome.Saved Then
                BaselineMaxAccounts = maxAccounts
            Else
                outcome = accOutcome
            End If
        End If
        Return New ServerActionResult(ExchangeAdminText.ConfigResult(outcome, Localization.T("Настройки сохранены. Применяются при следующем запуске сервера.")),
                                      outcome = ExchangeProcess.ConfigOutcome.Saved)
    End Function

    Friend Shared Function RetentionNote(days As Integer) As String
        Return Localization.TF("Срок хранения журналов в днях: {0}. Файлы создаются по дням UTC и очищаются ежедневно.", days)
    End Function
End Class
