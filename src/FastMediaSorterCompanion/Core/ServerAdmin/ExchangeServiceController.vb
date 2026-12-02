Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks

''' <summary>Firewall rule and Windows service: every member elevates through the existing helpers (one UAC prompt,
''' INSTALL-TRUST rule 7) and runs off the UI thread. FMSWIN-0393 stage 15-A2.</summary>
Friend NotInheritable Class ExchangeServiceController
    Private Sub New()
    End Sub

    Friend Shared Function FirewallRulePresent(snap As ExchangeSnapshot) As Boolean
        Return snap IsNot Nothing AndAlso snap.Firewall = ExchangeFirewall.RuleState.ThisProgram
    End Function

    Friend Shared Async Function FirewallEnableAsync() As Task(Of ServerActionResult)
        Dim outcome As ExchangeElevation.ElevatedOutcome = Await Task.Run(Function() ExchangeFirewall.EnableViaElevation())
        Return New ServerActionResult(ExchangeText.FirewallResult(outcome, withdrew:=False), outcome = ExchangeElevation.ElevatedOutcome.Succeeded)
    End Function

    Friend Shared Async Function FirewallRemoveAsync() As Task(Of ServerActionResult)
        Dim outcome As ExchangeElevation.ElevatedOutcome = Await Task.Run(Function() ExchangeFirewall.WithdrawViaElevation())
        Return New ServerActionResult(ExchangeText.FirewallResult(outcome, withdrew:=True), outcome = ExchangeElevation.ElevatedOutcome.Succeeded)
    End Function

    Friend Shared Async Function ServiceStartAsync() As Task(Of ServerActionResult)
        Dim r As ServiceControl.ManageResult = Await Task.Run(Function() ExchangeService.StartOrStop(True))
        Return New ServerActionResult(ExchangeText.ServiceResult(r), r = ServiceControl.ManageResult.Succeeded)
    End Function

    Friend Shared Async Function ServiceStopAsync() As Task(Of ServerActionResult)
        Dim r As ServiceControl.ManageResult = Await Task.Run(Function() ExchangeService.StartOrStop(False))
        Return New ServerActionResult(ExchangeText.ServiceResult(r), r = ServiceControl.ManageResult.Succeeded)
    End Function

    Friend Shared Async Function RegisterAsync() As Task(Of ServerActionResult)
        Dim r As ServiceControl.ManageResult = Await Task.Run(Function() ExchangeService.Manage(ExchangeService.RegisterVerb()))
        Return New ServerActionResult(ExchangeText.ServiceResult(r), r = ServiceControl.ManageResult.Succeeded)
    End Function

    Friend Shared Async Function RemoveAsync() As Task(Of ServerActionResult)
        Dim r As ServiceControl.ManageResult = Await Task.Run(Function() ExchangeService.Manage(ExchangeService.Verb.Remove))
        Return New ServerActionResult(ExchangeText.ServiceResult(r), r = ServiceControl.ManageResult.Succeeded)
    End Function
End Class
