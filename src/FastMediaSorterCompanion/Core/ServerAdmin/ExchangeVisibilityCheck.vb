Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Outside visibility check and connection-diagnosis context for the exchange server endpoint. FMSWIN-0393 stage 15-A2.</summary>
Friend NotInheritable Class ExchangeVisibilityCheck
    Private Sub New()
    End Sub

    Friend Structure CheckOutcome
        Public ReadOnly Result As ServerActionResult
        Public ReadOnly Verdict As OutsideVisibilityVerdict
        Public Sub New(result As ServerActionResult, verdict As OutsideVisibilityVerdict)
            Me.Result = result
            Me.Verdict = verdict
        End Sub
    End Structure

    ''' <summary>The body of OnXCheckVisibilityClicked: the verdict line and its tone.</summary>
    Friend Shared Async Function RunAsync(endpoint As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim detailed As CheckOutcome = Await CheckDetailedAsync(endpoint, ct)
        Return detailed.Result
    End Function

    ''' <summary>Same check with the typed verdict for callers that toggle the diagnosis door button.</summary>
    Friend Shared Async Function CheckDetailedAsync(endpoint As String, ct As CancellationToken,
                                                    Optional modelKind As String = "none") As Task(Of CheckOutcome)
        Dim trimmed As String = If(endpoint, "").Trim()
        If trimmed.Length = 0 Then
            Return New CheckOutcome(New ServerActionResult("", True), OutsideVisibilityVerdict.CouldNotCheck)
        End If
        Try
            Dim checker As New OutsideVisibilityChecker()
            Dim outcome As OutsideVisibilityResult = Await checker.CheckAsync(trimmed, ct).ConfigureAwait(False)
            AppFileLogger.LogStamped("Exchange: outside visibility check of port " & outcome.Port.ToString() & " -> " & outcome.Verdict.ToString() &
                                     "; the window showed kind=" & If(String.IsNullOrEmpty(modelKind), "none", modelKind))
            Select Case outcome.Verdict
                Case OutsideVisibilityVerdict.Reachable
                    Return New CheckOutcome(
                        New ServerActionResult(ConnectionDiagnosisLocalization.GetUiText("reachable", Localization.CurrentCode), True),
                        outcome.Verdict)
                Case OutsideVisibilityVerdict.NotReachable
                    Dim text As String = ConnectionDiagnosisLocalization.GetUiText("not_reachable", Localization.CurrentCode) & " " &
                                         ConnectionDiagnosisLocalization.GetUiText("likely_causes", Localization.CurrentCode)
                    Return New CheckOutcome(New ServerActionResult(text, False), outcome.Verdict)
                Case Else
                    Return New CheckOutcome(
                        New ServerActionResult(ConnectionDiagnosisLocalization.GetUiText("could_not_check", Localization.CurrentCode), False),
                        outcome.Verdict)
            End Select
        Catch ex As Exception
            Return New CheckOutcome(
                New ServerActionResult(ConnectionDiagnosisLocalization.GetUiText("could_not_check", Localization.CurrentCode), False),
                OutsideVisibilityVerdict.CouldNotCheck)
        End Try
    End Function

    ''' <summary>The ConnectionDiagnosisContext of OnXDiagnoseClicked (ExchangeAdmin.vb:728), default port 443.</summary>
    Friend Shared Function DiagnosisContext(endpoint As String) As ConnectionDiagnosisContext
        Dim parts = ExchangeEndpointRules.SplitHostPort(endpoint, 443)
        Return New ConnectionDiagnosisContext(parts.Host, parts.Port, ConnectionDiagnosisTarget.Server, ConnectionDiagnosisMessages.UnreachableServer)
    End Function
End Class
