Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Net
Imports System.Net.Http
Imports System.Net.Sockets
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

    Private Shared ReadOnly OutsideLookupClient As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(4)}
    Private Shared ReadOnly OutsideLookupEndpoints As String() = {
        "https://api.ipify.org",
        "https://icanhazip.com"
    }

    ''' <summary>Looks up this PC's public internet address on explicit user request only (same plain-text echo
    ''' endpoints as the Share worker). Returns "" when offline, timed out or behind a non-public address.</summary>
    Friend Shared Async Function LookupOutsideHostAsync(ct As CancellationToken,
                                                        Optional fetcher As Func(Of String, CancellationToken, Task(Of String)) = Nothing) As Task(Of String)
        Dim fetch As Func(Of String, CancellationToken, Task(Of String)) = If(fetcher, AddressOf FetchPlainTextAsync)
        For Each url As String In OutsideLookupEndpoints
            ct.ThrowIfCancellationRequested()
            Try
                Dim body As String = Await fetch(url, ct).ConfigureAwait(False)
                Dim parsed As String = ParsePublicIp(body)
                If parsed.Length > 0 Then Return parsed
            Catch ex As OperationCanceledException
                If ct.IsCancellationRequested Then Throw
            Catch
                ' Try the next echo endpoint.
            End Try
        Next
        Return ""
    End Function

    Private Shared Async Function FetchPlainTextAsync(url As String, ct As CancellationToken) As Task(Of String)
        Using resp As HttpResponseMessage = Await OutsideLookupClient.GetAsync(url, ct).ConfigureAwait(False)
            If Not resp.IsSuccessStatusCode Then Return ""
            Return Await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(False)
        End Using
    End Function

    ''' <summary>Accepts a single public IPv4/IPv6 literal and rejects loopback, unspecified, private, link-local and CGNAT ranges.</summary>
    Friend Shared Function ParsePublicIp(rawText As String) As String
        Dim trimmed As String = If(rawText, "").Trim()
        If trimmed.Length = 0 OrElse trimmed.Length > 64 Then Return ""
        Dim ip As IPAddress = Nothing
        If Not IPAddress.TryParse(trimmed, ip) Then Return ""
        If IPAddress.IsLoopback(ip) OrElse ip.Equals(IPAddress.Any) OrElse ip.Equals(IPAddress.IPv6Any) Then Return ""
        If ip.AddressFamily = AddressFamily.InterNetwork Then
            Dim b As Byte() = ip.GetAddressBytes()
            If b(0) = 10 Then Return ""
            If b(0) = 127 Then Return ""
            If b(0) = 0 Then Return ""
            If b(0) = 169 AndAlso b(1) = 254 Then Return ""
            If b(0) = 172 AndAlso b(1) >= 16 AndAlso b(1) <= 31 Then Return ""
            If b(0) = 192 AndAlso b(1) = 168 Then Return ""
            If b(0) = 100 AndAlso b(1) >= 64 AndAlso b(1) <= 127 Then Return ""
        ElseIf ip.AddressFamily = AddressFamily.InterNetworkV6 Then
            If ip.IsIPv6LinkLocal OrElse ip.IsIPv6SiteLocal OrElse ip.IsIPv6Multicast Then Return ""
            Dim b As Byte() = ip.GetAddressBytes()
            If (b(0) And &HFE) = &HFC Then Return "" ' fc00::/7 unique local
        Else
            Return ""
        End If
        Return ip.ToString()
    End Function
End Class
