Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, part 11-F1: the outside probe without a window. The network step and the clock are handed in, so no
''' fact opens a connection.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class InternetProbeTests

    Private Shared Sub InLanguage(code As String, body As Action)
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = code
            body()
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    Private Shared Function Answering(res As SftpProbe.ProbeResult) As Func(Of String, Integer, Task(Of SftpProbe.ProbeResult))
        Return Function(host, port) Task.FromResult(res)
    End Function

    ' The cases of SftpProbeTests' colour fact: a hang-up is a warning like an open port that is not SSH, never the green
    ' of an SSH answer and never the plain text of the inconclusive negative.
    <Theory>
    <InlineData(SftpProbe.ProbeResult.SshOk, "Success")>
    <InlineData(SftpProbe.ProbeResult.PortOpen, "Warning")>
    <InlineData(SftpProbe.ProbeResult.ClosedBeforeBanner, "Warning")>
    <InlineData(SftpProbe.ProbeResult.Refused, "Neutral")>
    <InlineData(SftpProbe.ProbeResult.Timeout, "Neutral")>
    <InlineData(SftpProbe.ProbeResult.BadInput, "Neutral")>
    Public Sub The_verdict_tone_follows_what_the_probe_really_knows(res As SftpProbe.ProbeResult, tone As String)
        Assert.Equal(tone, InternetProbe.VerdictTone(res))
    End Sub

    <Fact>
    Public Sub A_probe_that_never_ran_says_so_and_offers_no_detail()
        Dim probe As New InternetProbe(Answering(SftpProbe.ProbeResult.SshOk), Nothing)

        Assert.False(probe.Last.HasValue)
        Assert.False(probe.LastAt.HasValue)
        Assert.False(probe.IsBusy)
        InLanguage("ru", Sub() Assert.Equal("ещё не проверялось", probe.ResultLine()))
        InLanguage("en", Sub()
                             Assert.Equal("not checked yet", probe.ResultLine())
                             Assert.Equal("", probe.DetailText())
                         End Sub)
    End Sub

    <Fact>
    Public Async Function A_run_asks_the_host_without_the_port_and_keeps_the_answer_with_its_time() As Task
        Dim at As New DateTime(2026, 11, 27, 14, 5, 0)
        Dim asked As New List(Of String)()
        Dim probe As New InternetProbe(
            Function(host, port)
                asked.Add(host & "|" & port.ToString())
                Return Task.FromResult(SftpProbe.ProbeResult.Refused)
            End Function,
            Function() at)

        Dim res As SftpProbe.ProbeResult = Await probe.RunAsync("203.0.113.5:2222", 2222)

        Assert.Equal(SftpProbe.ProbeResult.Refused, res)
        Assert.Equal({"203.0.113.5|2222"}, asked)
        Assert.Equal(SftpProbe.ProbeResult.Refused, probe.Last.Value)
        Assert.Equal(at, probe.LastAt.Value)
        InLanguage("en", Sub()
                             Dim line As String = probe.ResultLine()
                             Assert.StartsWith(ShareText.AccessTestResultLine(res, "203.0.113.5:2222"), line)
                             Assert.EndsWith(at.ToString("t"), line)
                             Assert.Equal(ShareText.AccessPageTestDetail(res), probe.DetailText())
                         End Sub)
    End Function

    ' The page has no button the old window's detail names, so its inconclusive negative ends differently; every other
    ' verdict reads the same in both places.
    <Fact>
    Public Sub The_page_detail_names_the_router_group_only_where_the_old_one_named_a_button()
        InLanguage("ru", Sub()
                             For Each res In {SftpProbe.ProbeResult.Timeout, SftpProbe.ProbeResult.Refused}
                                 Assert.Contains("«Настройка роутера»", ShareText.AccessPageTestDetail(res))
                                 Assert.NotEqual(ShareText.AccessTestDetail(res), ShareText.AccessPageTestDetail(res))
                             Next
                             For Each res In {SftpProbe.ProbeResult.SshOk, SftpProbe.ProbeResult.PortOpen,
                                              SftpProbe.ProbeResult.ClosedBeforeBanner, SftpProbe.ProbeResult.BadInput}
                                 Assert.Equal(ShareText.AccessTestDetail(res), ShareText.AccessPageTestDetail(res))
                             Next
                         End Sub)
    End Sub

    <Fact>
    Public Async Function A_second_command_during_a_run_joins_it_and_the_row_shows_the_address() As Task
        Dim answer As New TaskCompletionSource(Of SftpProbe.ProbeResult)()
        Dim calls As Integer = 0
        Dim probe As New InternetProbe(
            Function(host, port)
                calls += 1
                Return answer.Task
            End Function,
            Nothing)

        Dim first As Task(Of SftpProbe.ProbeResult) = probe.RunAsync("pc.example:2222", 2222)
        Dim second As Task(Of SftpProbe.ProbeResult) = probe.RunAsync("pc.example:2222", 2222)

        Assert.Same(first, second)
        Assert.True(probe.IsBusy)
        InLanguage("en", Sub()
                             Assert.Equal(ShareText.AccessTestRunningLine("pc.example:2222"), probe.ResultLine())
                             Assert.Equal(ShareText.AccessTestTargetLine("pc.example:2222"), probe.DetailText())
                         End Sub)

        answer.SetResult(SftpProbe.ProbeResult.SshOk)
        Assert.Equal(SftpProbe.ProbeResult.SshOk, Await first)
        Assert.False(probe.IsBusy)
        Assert.Equal(1, calls)

        Await probe.RunAsync("pc.example:2222", 2222)
        Assert.Equal(2, calls)
    End Function

    <Fact>
    Public Async Function A_run_that_fails_leaves_no_verdict() As Task
        Dim fail As Boolean = False
        Dim probe As New InternetProbe(
            Function(host, port)
                If fail Then Return Task.FromException(Of SftpProbe.ProbeResult)(New InvalidOperationException("scripted"))
                Return Task.FromResult(SftpProbe.ProbeResult.SshOk)
            End Function,
            Nothing)
        Await probe.RunAsync("pc.example:2222", 2222)

        fail = True
        Await probe.RunAsync("pc.example:2222", 2222)

        Assert.False(probe.Last.HasValue)
        Assert.False(probe.LastAt.HasValue)
        Assert.False(probe.IsBusy)
        InLanguage("en", Sub() Assert.Equal("not checked yet", probe.ResultLine()))
    End Function

    <Fact>
    Public Async Function A_cancelled_run_keeps_the_previous_answer() As Task
        Dim pending As New TaskCompletionSource(Of SftpProbe.ProbeResult)()
        Dim hang As Boolean = False
        Dim probe As New InternetProbe(
            Function(host, port)
                If hang Then Return pending.Task
                Return Task.FromResult(SftpProbe.ProbeResult.PortOpen)
            End Function,
            Nothing)
        Await probe.RunAsync("pc.example:2222", 2222)
        hang = True

        Using cancel As New CancellationTokenSource()
            Dim run As Task(Of SftpProbe.ProbeResult) = probe.RunAsync("pc.example:2222", 2222, cancel.Token)
            cancel.Cancel()
            Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(Function() run)
        End Using

        Assert.False(probe.IsBusy)
        Assert.Equal(SftpProbe.ProbeResult.PortOpen, probe.Last.Value)
    End Function

    <Theory>
    <InlineData("203.0.113.5:2222", "203.0.113.5")>
    <InlineData("203.0.113.5", "203.0.113.5")>
    <InlineData("pc.example:22", "pc.example:22")>
    <InlineData("2001:db8::1:2222", "2001:db8::1")>
    <InlineData("2001:db8::2222", "2001:db8::2222")>
    Public Sub The_host_is_the_endpoint_without_its_port(endpoint As String, host As String)
        Assert.Equal(host, InternetProbe.HostOf(endpoint, 2222))
    End Sub

    <Fact>
    Public Sub The_old_window_keeps_its_one_line_verdicts()
        InLanguage("ru", Sub()
                             Assert.Equal("SFTP-сервер доступен: pc:22", InternetProbe.BriefLine(SftpProbe.ProbeResult.SshOk, "pc:22"))
                             Assert.Equal("Порт открыт, но SFTP не ответил: pc:22", InternetProbe.BriefLine(SftpProbe.ProbeResult.PortOpen, "pc:22"))
                             Assert.Equal(InternetProbe.BriefLine(SftpProbe.ProbeResult.Timeout, "pc:22"),
                                          InternetProbe.BriefLine(SftpProbe.ProbeResult.Refused, "pc:22"))
                             Assert.Equal("Адрес некорректен.", InternetProbe.BriefLine(SftpProbe.ProbeResult.BadInput, "pc:22"))
                         End Sub)
    End Sub

End Class
