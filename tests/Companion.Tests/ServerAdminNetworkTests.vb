Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Facts of ExchangeEndpointRules.SplitHostPort, ExchangeNetworkSettings and ExchangeVisibilityCheck (FMSWIN-0393 15-A2).</summary>
<Collection(UiLanguageCollection.Name)>
Public NotInheritable Class ServerAdminNetworkTests

    <Theory>
    <InlineData("example.org:8443", 443, "example.org", 8443)>
    <InlineData("example.org", 443, "example.org", 443)>
    <InlineData("[::1]:9000", 443, "[::1]", 9000)>
    <InlineData("host:70000", 443, "host", 443)>
    <InlineData("", 443, "", 443)>
    Public Sub SplitHostPort_handles_host_port_ipv6_and_defaults(input As String, defaultPort As Integer, expectedHost As String, expectedPort As Integer)
        Dim res = ExchangeEndpointRules.SplitHostPort(input, defaultPort)
        Assert.Equal(expectedHost, res.Host)
        Assert.Equal(expectedPort, res.Port)
    End Sub

    <Fact>
    Public Async Function NetworkSettings_writes_in_order_port_endpoint_range_and_restarts_running_console() As Task
        Dim calls As New List(Of String)()
        Dim net As New ExchangeNetworkSettings(
            Nothing,
            Function(listen)
                calls.Add("port:" & listen)
                Return ExchangeProcess.ListenOutcome.Saved
            End Function,
            Function(ep)
                calls.Add("endpoint:" & ep)
                Return ExchangeProcess.ConfigOutcome.Saved
            End Function,
            Function(r)
                calls.Add("range:" & r)
                Return ExchangeProcess.ConfigOutcome.Saved
            End Function,
            Function()
                calls.Add("stop")
                Return ExchangeProcess.StopOutcome.Stopped
            End Function,
            Function()
                calls.Add("start")
                Return ExchangeProcess.StartOutcome.Started
            End Function)
        net.BaselinePort = 22022
        net.BaselineEndpoint = ""
        net.BaselineRangeLow = 40000
        net.BaselineRangeHigh = 40100

        Dim model As New ExchangeGroupModel With {.Kind = ExchangeRunKind.RunningConsole, .Port = 22022}
        Dim results = Await net.ApplyAsync(22025, "share.example.org:22025", 41000, 41100, model, CancellationToken.None)

        Assert.Equal(3, results.Count)
        Assert.All(results, Sub(r) Assert.True(r.Ok))
        Assert.Equal({"port::22025", "stop", "start", "endpoint:share.example.org:22025", "range:41000-41100"}, calls.ToArray())
        Assert.Equal(22025, net.BaselinePort)
        Assert.Equal("share.example.org:22025", net.BaselineEndpoint)
        Assert.Equal(41000, net.BaselineRangeLow)
        Assert.Equal(41100, net.BaselineRangeHigh)
    End Function

    <Fact>
    Public Async Function NetworkSettings_stops_after_first_refusal() As Task
        Dim calls As New List(Of String)()
        Dim net As New ExchangeNetworkSettings(
            Nothing,
            Function(listen)
                calls.Add("port")
                Return ExchangeProcess.ListenOutcome.Failed
            End Function,
            Function(ep)
                calls.Add("endpoint")
                Return ExchangeProcess.ConfigOutcome.Saved
            End Function,
            Function(r)
                calls.Add("range")
                Return ExchangeProcess.ConfigOutcome.Saved
            End Function,
            Function() ExchangeProcess.StopOutcome.Stopped,
            Function() ExchangeProcess.StartOutcome.Started)
        net.BaselinePort = 22022

        Dim model As New ExchangeGroupModel With {.Kind = ExchangeRunKind.Stopped, .Port = 22022}
        Dim results = Await net.ApplyAsync(22030, "share.example.org:22030", 41000, 41100, model, CancellationToken.None)

        Assert.Single(results)
        Assert.False(results(0).Ok)
        Assert.Equal("exchange.ports.port", results(0).RowId)
        Assert.Equal({"port"}, calls.ToArray())
    End Function

    <Fact>
    Public Sub NeedsPortQuestion_is_true_only_for_changed_port_with_console_or_service()
        Dim net As New ExchangeNetworkSettings(Nothing) With {.BaselinePort = 22022}
        Assert.False(net.NeedsPortQuestion(22022, New ExchangeGroupModel With {.Kind = ExchangeRunKind.RunningConsole}))
        Assert.False(net.NeedsPortQuestion(22025, New ExchangeGroupModel With {.Kind = ExchangeRunKind.Stopped}))
        Assert.True(net.NeedsPortQuestion(22025, New ExchangeGroupModel With {.Kind = ExchangeRunKind.RunningConsole}))
        Assert.True(net.NeedsPortQuestion(22025, New ExchangeGroupModel With {.Kind = ExchangeRunKind.ServiceRunning}))
        Assert.True(net.NeedsPortQuestion(22025, New ExchangeGroupModel With {.Kind = ExchangeRunKind.ServiceStopped}))
    End Sub

    <Fact>
    Public Sub ValidateRange_refuses_reversed_bounds_and_accepts_valid()
        Assert.NotEmpty(ExchangeNetworkSettings.ValidateRange(40100, 40000))
        Assert.Empty(ExchangeNetworkSettings.ValidateRange(40000, 40100))
    End Sub

    <Fact>
    Public Sub VisibilityCheck_DiagnosisContext_uses_SplitHostPort()
        Dim ctx As ConnectionDiagnosisContext = ExchangeVisibilityCheck.DiagnosisContext("share.example.org:8443")
        Assert.Equal("share.example.org", ctx.Host)
        Assert.Equal(8443, ctx.Port)
        Dim fallback As ConnectionDiagnosisContext = ExchangeVisibilityCheck.DiagnosisContext("share.example.org")
        Assert.Equal("share.example.org", fallback.Host)
        Assert.Equal(443, fallback.Port)
    End Sub

    <Theory>
    <InlineData("203.0.113.7", "203.0.113.7")>
    <InlineData("  198.51.100.42" & vbLf, "198.51.100.42")>
    <InlineData("2001:db8::1", "2001:db8::1")>
    <InlineData("127.0.0.1", "")>
    <InlineData("192.168.1.10", "")>
    <InlineData("10.0.0.5", "")>
    <InlineData("172.16.0.1", "")>
    <InlineData("100.64.0.1", "")>
    <InlineData("169.254.1.1", "")>
    <InlineData("fc00::1", "")>
    <InlineData("not-an-ip", "")>
    <InlineData("", "")>
    Public Sub ParsePublicIp_accepts_public_and_rejects_private_or_cgnat(raw As String, expected As String)
        Assert.Equal(expected, ExchangeVisibilityCheck.ParsePublicIp(raw))
    End Sub

    <Fact>
    Public Async Function LookupOutsideHostAsync_falls_back_to_second_endpoint() As Task
        Dim seen As New List(Of String)()
        Dim ip As String = Await ExchangeVisibilityCheck.LookupOutsideHostAsync(
            CancellationToken.None,
            Function(url, ct)
                seen.Add(url)
                If seen.Count = 1 Then Return Task.FromResult("192.168.1.5")
                Return Task.FromResult("203.0.113.9" & vbLf)
            End Function)
        Assert.Equal("203.0.113.9", ip)
        Assert.Equal(2, seen.Count)
    End Function

    <Fact>
    Public Async Function ServerAdminContext_SuggestOutsideEndpointAsync_prefers_hint_then_lookup() As Task
        Dim ctx As New ServerAdminContext(New ExchangeSettings(), New ExchangeSnapshot(), persistSettings:=False) With {
            .ExternalHostHint = Function() "203.0.113.10",
            .LookupOutsideHost = Function(ct) Task.FromResult("198.51.100.20")
        }
        Assert.Equal("203.0.113.10:22022", Await ctx.SuggestOutsideEndpointAsync(22022, CancellationToken.None))

        ctx.ExternalHostHint = Function() ""
        Assert.Equal("198.51.100.20:22025", Await ctx.SuggestOutsideEndpointAsync(22025, CancellationToken.None))
    End Function

    <Fact>
    Public Sub HomeServerTexts_avoid_specialist_jargon_in_english()
        Dim prev As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim texts As String() = {
                ExchangeText.ReachabilityNote(),
                ExchangeText.PortNote(),
                ExchangeAdminText.EndpointLabel(),
                ExchangeAdminText.EndpointNote(),
                ExchangeAdminText.FactOthersUnset(),
                ConnectionDiagnosisLocalization.GetUiText("not_reachable", "en"),
                ConnectionDiagnosisLocalization.GetUiText("likely_causes", "en")
            }
            For Each t As String In texts
                Assert.False(String.IsNullOrWhiteSpace(t))
                Assert.DoesNotContain("CGNAT", t, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("firewall", t, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("host:port", t, StringComparison.OrdinalIgnoreCase)
            Next
        Finally
            Localization.CurrentCode = prev
        End Try
    End Sub

End Class
