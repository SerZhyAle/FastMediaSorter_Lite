Option Strict On

Imports System.Collections.Generic
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, part 11-F1: the internet state without a window. Every outside read - the worker, the firewall
''' verdict, the gateway, the local address, the router and the clock - is handed in.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class InternetAccessModelTests

    Private Shared Sub InLanguage(code As String, body As Action)
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = code
            body()
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    ''' <summary>What the scripted outside world was asked.</summary>
    Private NotInheritable Class Outside
        Public ReadOnly Reads As New Queue(Of WorkerStatus)()
        Public ReadCount As Integer
        Public Waits As Integer
        Public Detections As Integer
        Public Verdict As PortVerdict = PortVerdict.Open

        Public Function Model() As InternetAccessModel
            Return New InternetAccessModel(
                Function()
                    ReadCount += 1
                    Return Task.FromResult(If(Reads.Count > 0, Reads.Dequeue(), Nothing))
                End Function,
                Function(port) Verdict,
                Function() "192.168.1.1",
                Function() "192.168.1.99",
                Function()
                    Detections += 1
                    Return New RouterIdentity With {.Vendor = "Acme", .Model = "R1"}
                End Function,
                Function(milliseconds, ct)
                    Waits += 1
                    Return Task.CompletedTask
                End Function)
        End Function
    End Class

    Private Shared Function Server(reach As WorkerReachability) As WorkerStatus
        Return New WorkerStatus With {.Running = True, .ListenPort = 2222, .Reachability = reach}
    End Function

    Private Shared Function WifiOnly() As WorkerReachability
        Return New WorkerReachability With {.LanAddress = "192.168.1.20"}
    End Function

    Private Shared Function Cgnat() As WorkerReachability
        Return New WorkerReachability With {.LanAddress = "192.168.1.20", .ExternalHost = "100.64.0.7", .IsCgnat = True}
    End Function

    Private Shared Function BothWays() As WorkerReachability
        Return New WorkerReachability With {.LanAddress = "192.168.1.20", .ExternalHost = "203.0.113.5", .ExternalPort = 40022,
            .PortMapMethod = "UPnP", .ExternalVerified = True, .ExternalPortChecked = True, .ExternalPortOpen = True}
    End Function

    Private Shared Function ManualForward() As WorkerReachability
        Return New WorkerReachability With {.LanAddress = "192.168.1.20", .ExternalHost = "203.0.113.5"}
    End Function

    Private Shared Function ModelOf(reach As WorkerReachability, Optional verdict As PortVerdict = PortVerdict.Open,
                                    Optional viaExchange As Boolean = False) As InternetAccessModel
        Dim model As New InternetAccessModel(
            Function() Task.FromResult(Of WorkerStatus)(Nothing),
            Function(port) verdict,
            Function() "192.168.1.1",
            Function() "192.168.1.99",
            Function() New RouterIdentity With {.Vendor = "Acme", .Model = "R1"},
            Function(ms, ct) Task.CompletedTask,
            Function() viaExchange)
        model.Apply(Server(reach))
        Return model
    End Function

    ' --- the state row ----------------------------------------------------------

    <Fact>
    Public Sub A_closed_firewall_is_the_danger_whatever_the_outside_says()
        Dim model As InternetAccessModel = ModelOf(BothWays(), PortVerdict.Blocked)

        Assert.Equal("Danger", model.SummaryTone())
        Assert.False(model.WorksBothWays)
        InLanguage("ru", Sub() Assert.Equal(ShareText.AccessStateLine(model.Reach, 40022, PortVerdict.Blocked, 2222), model.SummaryText()))
    End Sub

    <Fact>
    Public Sub Cgnat_and_a_home_network_only_are_warnings()
        For Each reach As WorkerReachability In {Cgnat(), WifiOnly()}
            Dim model As InternetAccessModel = ModelOf(reach)
            Assert.Equal("Warning", model.SummaryTone())
            Assert.False(model.WorksBothWays)
        Next
    End Sub

    <Fact>
    Public Sub An_outside_answer_is_success_and_works_both_ways()
        Dim model As InternetAccessModel = ModelOf(BothWays())

        Assert.Equal("Success", model.SummaryTone())
        Assert.True(model.WorksBothWays)
    End Sub

    <Fact>
    Public Sub An_unknown_state_claims_nothing()
        Dim empty As InternetAccessModel = New Outside().Model()
        Assert.Equal("Neutral", empty.SummaryTone())
        Assert.Equal(PortVerdict.NotChecked, empty.Verdict)
        Assert.Equal("-", empty.PortText())
        Assert.Equal("-", empty.AddressText())

        Dim stopped As InternetAccessModel = New Outside().Model()
        stopped.Apply(New WorkerStatus With {.Running = False, .ListenPort = 2222})
        Assert.Equal("Neutral", stopped.SummaryTone())
        Assert.Equal("-", stopped.PortText())
        InLanguage("ru", Sub()
                             Dim line As String = "Запустите общий доступ, чтобы настроить интернет."
                             Assert.Equal(line, stopped.SummaryText())
                             Assert.Equal(line, stopped.HeadlineText())
                             Assert.Equal(line, stopped.RouterSteps())
                             Assert.Equal("", stopped.NextStepText())
                             Assert.Equal("", stopped.GuidanceText())
                         End Sub)
    End Sub

    ' --- the rows ---------------------------------------------------------------

    <Fact>
    Public Sub The_port_row_says_who_opened_the_way()
        Dim mapped As InternetAccessModel = ModelOf(BothWays())
        Dim manual As InternetAccessModel = ModelOf(ManualForward())

        InLanguage("en", Sub()
                             Assert.Equal("40022, automatically (UPnP)", mapped.PortText())
                             Assert.Equal("2222, manually on the router", manual.PortText())
                         End Sub)
        Assert.Equal("203.0.113.5:40022", mapped.AddressText())
        Assert.Equal("203.0.113.5:2222", manual.AddressText())
    End Sub

    <Fact>
    Public Sub An_address_to_probe_needs_a_running_server_an_outside_host_and_no_cgnat()
        Assert.True(ModelOf(ManualForward()).HasOutsideAddress)
        Assert.False(ModelOf(WifiOnly()).HasOutsideAddress)
        Assert.False(ModelOf(Cgnat()).HasOutsideAddress)
        Assert.False(ModelOf(Nothing).HasOutsideAddress)
    End Sub

    <Theory>
    <InlineData(PortVerdict.Open, "Port 2222 is open in Windows Firewall")>
    <InlineData(PortVerdict.Blocked, "Windows Firewall blocks port 2222 - devices on this network will not connect directly.")>
    <InlineData(PortVerdict.Unknown, "Windows Firewall could not be checked - test the connection from the phone.")>
    <InlineData(PortVerdict.NotChecked, "not checked")>
    Public Sub The_firewall_row_says_the_cached_verdict(verdict As PortVerdict, english As String)
        Dim model As InternetAccessModel = ModelOf(WifiOnly(), verdict)

        InLanguage("en", Sub() Assert.Equal(english, model.FirewallText()))
    End Sub

    <Fact>
    Public Sub Firewall_line_distinguishes_with_and_without_a_live_exchange_account()
        Dim withoutAccount As InternetAccessModel = ModelOf(WifiOnly(), PortVerdict.Blocked, viaExchange:=False)
        Dim withAccount As InternetAccessModel = ModelOf(WifiOnly(), PortVerdict.Blocked, viaExchange:=True)

        InLanguage("ru", Sub()
                             Assert.Contains("устройства в этой сети не подключатся напрямую", withoutAccount.FirewallText())
                             Assert.DoesNotContain("сервер обмена", withoutAccount.FirewallText())
                             Assert.Contains("устройства учётной записи подключаются через сервер обмена", withAccount.FirewallText())
                             Assert.DoesNotContain("сервер обмена", withoutAccount.SummaryText())
                             Assert.Contains("сервер обмена", withAccount.SummaryText())
                             Assert.DoesNotContain("сервер обмена", ShareText.PortBlockedLine(61522, False))
                             Assert.Contains("сервер обмена", ShareText.PortBlockedLine(61522, True))
                         End Sub)

        InLanguage("en", Sub()
                             Assert.Contains("devices on this network will not connect directly", withoutAccount.FirewallText())
                             Assert.DoesNotContain("exchange server", withoutAccount.FirewallText())
                             Assert.Contains("exchange server", withAccount.FirewallText())
                             Assert.DoesNotContain("exchange server", withoutAccount.SummaryText())
                             Assert.Contains("exchange server", withAccount.SummaryText())
                             Assert.DoesNotContain("exchange server", ShareText.PortBlockedLine(61522, False))
                             Assert.Contains("exchange server", ShareText.PortBlockedLine(61522, True))
                         End Sub)

        Dim readingsNoAcc As New DiagnosticReadings With {.SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True, .WorkerAnswered = True, .SftpRunning = True, .Port = 61522, .PortVerdict = PortVerdict.Blocked, .ExchangeSharingLive = False}
        Dim readingsWithAcc As New DiagnosticReadings With {.SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True, .WorkerAnswered = True, .SftpRunning = True, .Port = 61522, .PortVerdict = PortVerdict.Blocked, .ExchangeSharingLive = True}
        InLanguage("en", Sub()
                             Dim lineOff As DiagnosticLine = DiagnosticsModel.Checks(readingsNoAcc).Find(Function(l) l.Check = DiagnosticCheck.Firewall)
                             Dim lineOn As DiagnosticLine = DiagnosticsModel.Checks(readingsWithAcc).Find(Function(l) l.Check = DiagnosticCheck.Firewall)
                             Assert.DoesNotContain("exchange server", lineOff.Reason)
                             Assert.Contains("exchange server", lineOn.Reason)
                         End Sub)
    End Sub

    <Fact>
    Public Sub A_port_nobody_answers_reads_as_the_main_window_says_it()
        Dim model As InternetAccessModel = ModelOf(WifiOnly(), PortVerdict.NotListening)

        InLanguage("en", Sub() Assert.Equal(ShareText.PortNotAcceptingLine(2222), model.FirewallText()))
    End Sub

    ' --- the next step and the router -------------------------------------------

    <Fact>
    Public Sub The_next_step_names_only_what_the_page_has()
        Dim mappedUnchecked As New WorkerReachability With {.ExternalHost = "203.0.113.5", .PortMapMethod = "UPnP"}
        Dim cases As New List(Of InternetAccessModel) From {
            ModelOf(BothWays(), PortVerdict.Blocked), ModelOf(BothWays()), ModelOf(Cgnat()),
            ModelOf(mappedUnchecked), ModelOf(ManualForward())}

        InLanguage("ru", Sub()
                             Dim seen As New HashSet(Of String)()
                             For Each model As InternetAccessModel In cases
                                 Dim line As String = model.NextStepText()
                                 Assert.StartsWith("Дальше", line)
                                 Assert.DoesNotContain("Как настроить доступ через интернет", line)
                                 Assert.DoesNotContain("вверху", line)
                                 Assert.DoesNotContain("кнопки ниже", line)
                                 Assert.DoesNotContain("«Поделиться»", line)
                                 seen.Add(line)
                             Next
                             Assert.Equal(cases.Count, seen.Count)
                         End Sub)
        Assert.Equal("", ModelOf(Nothing).NextStepText())
    End Sub

    <Fact>
    Public Sub The_manual_forward_steps_carry_the_values_and_the_page_button()
        Dim model As InternetAccessModel = ModelOf(ManualForward())

        InLanguage("ru", Sub()
                             Dim steps As String = model.RouterSteps()
                             Assert.Contains("http://192.168.1.1", steps)
                             Assert.Contains("2222 -> 192.168.1.20:2222", steps)
                             Assert.Contains("«Открыть настройки роутера»", steps)
                             Assert.DoesNotContain("«Открыть роутер»", steps)
                             Assert.DoesNotContain(ShareText.SecurityText(), steps)
                         End Sub)
    End Sub

    <Fact>
    Public Sub The_old_window_keeps_its_headline_and_its_text()
        Dim model As InternetAccessModel = ModelOf(ManualForward())

        InLanguage("ru", Sub()
                             Assert.Equal("Внешний адрес: 203.0.113.5:2222 (нужен проброс порта)", model.HeadlineText())
                             Assert.Equal(ShareText.SecurityText() & Environment.NewLine & Environment.NewLine &
                                          ShareText.PortForwardText("http://192.168.1.1", 2222, "192.168.1.20", 2222),
                                          model.GuidanceText())
                             Assert.Equal("Доступно из интернета: 203.0.113.5:40022", ModelOf(BothWays()).HeadlineText())
                             Assert.Equal("За CGNAT - извне недоступно.", ModelOf(Cgnat()).HeadlineText())
                             Assert.Equal("Внешний адрес неизвестен - узнайте в роутере.", ModelOf(WifiOnly()).HeadlineText())
                             Assert.Equal(ShareText.CgnatText(), ModelOf(Cgnat()).RouterSteps())
                             Assert.Equal(ShareText.ExternalUnverifiedText(),
                                          ModelOf(New WorkerReachability With {.PortMapMethod = "UPnP"}).RouterSteps())
                         End Sub)
    End Sub

    <Fact>
    Public Sub The_home_address_falls_back_to_this_programs_own_guess()
        Assert.Equal("192.168.1.20", ModelOf(WifiOnly()).LanAddress())
        Assert.Equal("192.168.1.99", ModelOf(New WorkerReachability()).LanAddress())
    End Sub

    ' --- reading ----------------------------------------------------------------

    <Fact>
    Public Async Function Reading_polls_until_the_reachability_is_determined() As Task
        Dim outsideWorld As New Outside()
        For Each status As WorkerStatus In {Server(Nothing), Server(Nothing), Nothing, Server(WifiOnly()), Server(Nothing)}
            outsideWorld.Reads.Enqueue(status)
        Next
        Dim model As InternetAccessModel = outsideWorld.Model()
        Dim renders As Integer = 0

        Await model.ReadStatusAsync(True, Sub() renders += 1)

        Assert.Equal(4, outsideWorld.ReadCount)
        Assert.Equal(3, outsideWorld.Waits)
        Assert.Equal(4, renders)
        Assert.NotNull(model.Reach)
    End Function

    <Fact>
    Public Async Function Polling_gives_up_after_its_attempts_and_a_single_read_does_not_poll() As Task
        Dim stuck As New Outside()
        For i As Integer = 0 To InternetAccessModel.PollAttempts + 3
            stuck.Reads.Enqueue(Server(Nothing))
        Next
        Await stuck.Model().ReadStatusAsync(True)
        Assert.Equal(InternetAccessModel.PollAttempts + 1, stuck.ReadCount)
        Assert.Equal(InternetAccessModel.PollAttempts, stuck.Waits)

        Dim single1 As New Outside()
        single1.Reads.Enqueue(Server(Nothing))
        Await single1.Model().ReadStatusAsync(False)
        Assert.Equal(1, single1.ReadCount)
        Assert.Equal(0, single1.Waits)
    End Function

    <Fact>
    Public Async Function An_abandoned_reading_takes_nothing_more() As Task
        Dim outsideWorld As New Outside()
        outsideWorld.Reads.Enqueue(Server(WifiOnly()))
        Dim model As InternetAccessModel = outsideWorld.Model()
        Dim renders As Integer = 0

        Await model.ReadStatusAsync(True, Sub() renders += 1, Function() True)

        Assert.Equal(0, renders)
        Assert.Null(model.Status)
    End Function

    <Fact>
    Public Async Function A_refresh_keeps_the_last_status_and_detects_the_router_once() As Task
        Dim outsideWorld As New Outside()
        Dim model As InternetAccessModel = outsideWorld.Model()
        Assert.Equal("", model.RouterModel)

        Await model.RefreshAsync(Server(WifiOnly()), Nothing)
        Await model.RefreshAsync(Nothing, Nothing)

        Assert.True(model.Running)
        Assert.Equal("Acme R1", model.RouterModel)
        Assert.Equal("192.168.1.1", model.RouterAddress)
        Assert.Equal(1, outsideWorld.Detections)
    End Function

End Class
