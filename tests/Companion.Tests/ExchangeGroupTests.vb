Option Strict On

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The "Media Exchange Server" settings group and its tray item (tickets 142, 143, 144): what it decides
''' (a pure model), when it exists at all, that the four section lists agree, that nothing starts or
''' elevates outside a click, that the name comes only from ProductNames, and a headless layout check.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ExchangeGroupTests
    Implements IDisposable

    Private ReadOnly _dirs As New List(Of String)()

    Public Sub New()
        ExchangeTestSupport.Reset()
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        ExchangeTestSupport.Reset()
        For Each d As String In _dirs
            ExchangeTestSupport.DeleteQuietly(d)
        Next
    End Sub

    Private Function Component(withExe As Boolean) As String
        Dim d As String = ExchangeTestSupport.MakeFakeComponent(withExe, withExe, False)
        _dirs.Add(d)
        Return d
    End Function

    ''' <summary>An inspect answer of the accounts model (162): <paramref name="accounts"/> accounts, a listen address, optionally a certificate.</summary>
    Private Shared Function Report(accounts As Integer, Optional listen As String = ":22022", Optional cert As Boolean = False) As ExchangeProcess.InspectReport
        Return New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = accounts, .Devices = accounts * 2,
            .Listen = listen, .CertPresent = cert, .Fingerprint = If(cert, "SHA256:abc", ""), .ConfigPresent = accounts > 0}
    End Function

    ' --- the model ----------------------------------------------------------------------------------

    <Fact>
    Public Sub No_account_is_not_configured_offers_no_start_and_offers_the_wizard()
        Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(0)})
        Assert.Equal(ExchangeRunKind.NotConfigured, m.Kind)
        Assert.False(m.ShowStart)
        Assert.False(m.ShowStop)
        Assert.False(m.ShowReachabilityNote)
        Assert.Equal(0, m.Accounts)
        ' the one-person case: one button, because the manual path is a dozen steps (168 Q168-1)
        Assert.True(m.ShowWizard)
        Assert.True(m.ShowAccounts)
        Assert.True(m.ShowConfigRows)
    End Sub

    <Fact>
    Public Sub The_wizard_is_offered_only_while_nothing_exists_nothing_runs_and_no_service_owns_the_server()
        Assert.False(ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1)}).ShowWizard, "an account exists")
        Assert.False(ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(0), .ConsolePid = 7}).ShowWizard, "a server runs")
        Assert.False(ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(0), .ServiceExists = True}).ShowWizard, "a service owns the server")
        Assert.False(ExchangeGroupModel.Build(New ExchangeSnapshot()).ShowWizard, "the binary was not asked")
    End Sub

    <Fact>
    Public Sub The_configuration_rows_exist_only_when_the_binary_answered_and_the_certificate_rows_never_for_a_service()
        Dim unread As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot())
        Assert.False(unread.ShowConfigRows)
        Assert.False(unread.ShowAccounts)
        Assert.False(unread.ShowCertificateActions)
        Dim console As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1, ":22022", True)})
        Assert.True(console.ShowCertificateActions)
        Assert.False(console.ShowCertificateServiceNote)
        ' a registered service keeps its own store, which this user cannot write - no new elevation is added for it (168 rule 3)
        Dim service As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1, ":22022", True), .ServiceExists = True})
        Assert.False(service.ShowCertificateActions)
        Assert.True(service.ShowCertificateServiceNote)
        Assert.True(service.ShowConfigRows)
    End Sub

    <Fact>
    Public Sub A_configured_stopped_server_offers_start_and_the_port()
        Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1, "127.0.0.1:2222")})
        Assert.Equal(ExchangeRunKind.Stopped, m.Kind)
        Assert.True(m.ShowStart)
        Assert.False(m.ShowStop)
        Assert.Equal(2222, m.Port)
        Assert.True(m.ShowKeepRunning)
    End Sub

    <Fact>
    Public Sub A_running_console_server_offers_stop_says_reachability_is_not_verified_and_shows_the_fingerprint()
        Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1, ":22022", True), .ConsolePid = 4242})
        Assert.Equal(ExchangeRunKind.RunningConsole, m.Kind)
        Assert.True(m.ShowStop)
        Assert.False(m.ShowStart)
        Assert.True(m.ShowReachabilityNote)
        Assert.True(m.ShowFingerprint)
        Assert.Equal(4242, m.Pid)
    End Sub

    <Fact>
    Public Sub The_service_wins_the_console_start_is_hidden_and_the_service_rows_follow_its_state()
        For Each state As ServiceControl.ServiceState In {ServiceControl.ServiceState.Stopped, ServiceControl.ServiceState.Running,
                                                          ServiceControl.ServiceState.Starting, ServiceControl.ServiceState.Stopping}
            Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {
                .Report = Report(1), .ServiceExists = True, .ServiceState = state, .CanRemoveService = True})
            Assert.False(m.ShowStart, "console Start must be hidden while the service exists (" & state.ToString() & ")")
            Assert.True(m.ShowServiceWinsNote)
            Assert.False(m.ShowKeepRunning)
            Assert.True(m.ShowRemoveService)
            Assert.False(m.ShowRegisterService)
            Assert.Equal(state = ServiceControl.ServiceState.Stopped, m.ShowServiceStart)
            Assert.Equal(state = ServiceControl.ServiceState.Running OrElse state = ServiceControl.ServiceState.Starting, m.ShowServiceStop)
        Next
    End Sub

    <Fact>
    Public Sub Register_is_offered_only_when_the_snapshot_allows_it_and_no_service_exists()
        Dim without As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1)})
        Assert.False(without.ShowRegisterService)
        Assert.False(without.ShowServiceRows)
        Dim withHelper As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1), .CanRegisterService = True})
        Assert.True(withHelper.ShowRegisterService)
        Assert.True(withHelper.ShowServiceRows)
    End Sub

    <Fact>
    Public Sub The_firewall_buttons_follow_the_real_rule_state()
        Dim none As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1), .CanChangeFirewall = True, .Firewall = ExchangeFirewall.RuleState.None})
        Assert.True(none.ShowFirewallEnable)
        Assert.False(none.ShowFirewallRemove)
        Dim present As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1), .CanChangeFirewall = True, .Firewall = ExchangeFirewall.RuleState.ThisProgram})
        Assert.False(present.ShowFirewallEnable)
        Assert.True(present.ShowFirewallRemove)
        Dim noHelper As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1), .CanChangeFirewall = False, .Firewall = ExchangeFirewall.RuleState.None})
        Assert.False(noHelper.ShowFirewallEnable OrElse noHelper.ShowFirewallRemove)
    End Sub

    <Fact>
    Public Sub An_unanswered_inspect_is_unreadable_never_no_account()
        Assert.Equal(ExchangeRunKind.Unreadable, ExchangeGroupModel.Build(New ExchangeSnapshot()).Kind)
        Assert.Equal(ExchangeRunKind.Unreadable, ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = New ExchangeProcess.InspectReport()}).Kind)
    End Sub

    <Fact>
    Public Sub Every_state_has_a_line_a_summary_and_a_tray_text_in_every_language_and_the_tray_carries_the_name()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                For Each kind As ExchangeRunKind In [Enum].GetValues(GetType(ExchangeRunKind))
                    Dim m As New ExchangeGroupModel With {.Kind = kind, .Port = 2222, .Pid = 7}
                    Assert.False(String.IsNullOrWhiteSpace(ExchangeText.StateLine(m)), code & " " & kind.ToString())
                    Assert.False(String.IsNullOrWhiteSpace(m.SummaryText()), code & " " & kind.ToString())
                    Assert.Contains(ProductNames.ExchangeServer, ExchangeText.TrayItem(kind))
                Next
                Assert.Contains("2222", New ExchangeGroupModel With {.Kind = ExchangeRunKind.RunningConsole, .Port = 2222}.SummaryText())
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub The_tray_kind_comes_from_two_cheap_reads()
        Assert.Equal(ExchangeRunKind.RunningConsole, ExchangeText.TrayKind(True, False, ServiceControl.ServiceState.NotInstalled))
        Assert.Equal(ExchangeRunKind.Stopped, ExchangeText.TrayKind(False, False, ServiceControl.ServiceState.NotInstalled))
        Assert.Equal(ExchangeRunKind.ServiceRunning, ExchangeText.TrayKind(False, True, ServiceControl.ServiceState.Running))
        Assert.Equal(ExchangeRunKind.ServiceStopped, ExchangeText.TrayKind(True, True, ServiceControl.ServiceState.Stopped))
    End Sub

    <Fact>
    Public Sub A_service_the_scm_will_not_describe_is_never_shown_as_stopped()
        ' the tray said "stopped" while the server ran: an unknown or a transitional state fell into the
        ' stopped branch. Only a read that says Stopped may produce the word.
        Assert.Equal(ExchangeRunKind.Unreadable, ExchangeText.TrayKind(False, True, ServiceControl.ServiceState.Unknown))
        Assert.Equal(ExchangeRunKind.Unreadable, ExchangeText.TrayKind(True, True, ServiceControl.ServiceState.Unknown))
        Assert.Equal(ExchangeRunKind.ServiceStarting, ExchangeText.TrayKind(False, True, ServiceControl.ServiceState.Starting))
        Assert.Equal(ExchangeRunKind.ServiceStopping, ExchangeText.TrayKind(False, True, ServiceControl.ServiceState.Stopping))
    End Sub

    <Fact>
    Public Sub The_tray_says_stopped_only_for_a_stopped_server_and_the_bare_name_for_a_state_it_has_not_read()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim stopped As String = ExchangeText.TrayItem(ExchangeRunKind.ServiceStopped)
                Assert.Equal(stopped, ExchangeText.TrayItem(ExchangeRunKind.Stopped))
                For Each unread As ExchangeRunKind In {ExchangeRunKind.Unreadable, ExchangeRunKind.NotConfigured, ExchangeRunKind.ServiceStopping}
                    Dim line As String = ExchangeText.TrayItem(unread)
                    Assert.Equal(ProductNames.ExchangeServer, line)
                    Assert.NotEqual(stopped, line)
                Next
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub The_window_never_calls_an_unreadable_service_stopped()
        For Each state As ServiceControl.ServiceState In {ServiceControl.ServiceState.Unknown}
            Dim m As ExchangeGroupModel = ExchangeGroupModel.Build(New ExchangeSnapshot With {.Report = Report(1), .ServiceExists = True, .ServiceState = state})
            Assert.Equal(ExchangeRunKind.Unreadable, m.Kind)
        Next
    End Sub

    ' --- nothing runs, elevates or starts outside a click -----------------------------------------------

    <Fact>
    Public Sub The_server_is_started_only_from_the_group_s_own_handlers()
        Dim callers As New List(Of String)()
        For Each p As String In ExchangeTestSupport.CompanionSources()
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(p))
            If Regex.IsMatch(code, "ExchangeProcess\.Start\(") Then callers.Add(Path.GetFileName(p))
        Next
        ' FMSWIN-0393 15-A1/A2/15-J: console start, port-change restart and one-click wizard live in Core/ServerAdmin and Core/ExchangeServerWizard.
        Assert.Equal({"ExchangeNetworkSettings.vb", "ExchangeRunController.vb", "ExchangeServerWizard.vb"}, callers.OrderBy(Function(c) c, StringComparer.Ordinal).ToArray())
        Dim wizardCallers As New List(Of String)()
        For Each wp As String In ExchangeTestSupport.CompanionSources()
            If Regex.IsMatch(ExchangeTestSupport.CodeOnly(File.ReadAllText(wp)), "ExchangeServerWizard\.RunAsync\(") Then wizardCallers.Add(Path.GetFileName(wp))
        Next
        Assert.Equal({"ServerSetupDialog.vb"}, wizardCallers.OrderBy(Function(c) c, StringComparer.Ordinal).ToArray())
    End Sub

    <Fact>
    Public Sub The_helpers_are_launched_only_from_button_handlers()
        Dim byFile As New Dictionary(Of String, Integer)()
        For Each p As String In ExchangeTestSupport.CompanionSources()
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(p))
            Dim n As Integer = Regex.Matches(code, "ExchangeFirewall\.(Enable|Withdraw)ViaElevation\(|ExchangeService\.(Manage|StartOrStop)\(|ExchangeElevation\.Run(Short)?Helper\(").Count
            If n > 0 Then byFile(Path.GetFileName(p)) = n
        Next
        ' Core/ServerAdmin/ExchangeServiceController.vb wraps the elevated helpers for the kit server window.
        Assert.Contains("ExchangeServiceController.vb", byFile.Keys)
        For Each name As String In byFile.Keys
            Assert.Contains(name, {"ExchangeServiceController.vb", "ExchangeFirewall.vb", "ExchangeService.vb", "ExchangeFirstRunActions.vb"})
        Next
    End Sub

    <Fact>
    Public Sub Nothing_outside_the_group_and_the_tray_knows_the_exchange_server()
        Dim allowed As String() = {"ExchangeProcess.vb", "ExchangeSettings.vb", "ExchangePasswordPolicy.vb", "ExchangeElevation.vb",
                                   "ExchangeFirewall.vb", "ExchangeService.vb", "ExchangeGroupModel.vb", "ExchangeText.vb",
                                   "ExchangeProducerSettings.vb",   ' ticket 148: the producer's endpoint rules read the local server's default port
                                   "ExchangeProducerText.vb",       ' ticket 148: the producer's words reuse the server group's password-floor sentences
                                   "Share_Settings_Form.ExchangeProducer.vb",   ' ticket 148: the producer rows read this PC's server (port, pin, run state)
                                   "Exchange_Password_Form.vb", "Share_Settings_Form.Exchange.vb", "Share_Settings_Form.vb",
                                   "Share_Settings_Form.UiContext.vb", "Share_Settings_Form.Navigation.vb", "Share_Settings_Form.Contract.vb", "Share_Settings_Form.Discovery.vb", "Share_Settings_Form.Destination.vb", "MainWindow.Settings.vb", "TrayContext.vb"}
        ' ticket 168: the administration files are part of the group
        allowed = allowed.Concat({"ExchangeAdmin.vb", "ExchangeAdminModel.vb", "ExchangeAdminText.vb", "ExchangeServerWizard.vb", "Exchange_Account_Admin_Form.vb",
                                  "Exchange_Server_Wizard_Form.vb", "Share_Settings_Form.ExchangeAdmin.vb", "Share_Settings_Form.ExchangeHost.vb",
                                  "Server_Welcome_Form.vb", "MainWindow.Welcome.vb", "Server_Welcome_Form.ExchangeFirstRun.vb",
                                  "ExchangeFirstRunModel.vb", "ServerWelcomeModel.vb", "ExchangeFirstRunActions.vb"}).ToArray()   ' gated onboarding reuses the existing exchange acts
        ' ticket 187 T-2: the operator's connection string is built by the server binary, shown in its own window beside the fingerprint
        allowed = allowed.Concat({"ExchangeConnectionStringText.vb", "Exchange_Connection_String_Form.vb"}).ToArray()
        ' 2026-10-12 (owner): the local join - this PC enrols itself in the server that runs on it, so it asks the binary and the service for their address and certificate
        allowed = allowed.Concat({"ExchangeLocalJoin.vb"}).ToArray()
        ' spec 245: remote administration forms and settings card
        allowed = allowed.Concat({"Share_Settings_Form.ExchangeRemoteAdmin.vb", "Exchange_Admin_Browser_Form.vb"}).ToArray()
        ' ticket L0278: the remote dialogs reuse the group's password-floor sentences (ExchangeText); RemoteAdminSeparationTests denies the rest
        allowed = allowed.Concat({"Share_Settings_Form.RemoteExchangeActions.vb"}).ToArray()
        ' tickets FMSWIN-0376..0379, FMSWIN-0399 (10-A1/10-B): the overview card, page breadcrumb table, welcome-replay task menu,
        ' the read-only tray/overview snapshot reader (ManagerSnapshotInputs, replacing DiagnosticsRunner), and the kit installed-parts reader
        allowed = allowed.Concat({"OverviewState.vb", "LocationLine.vb", "MainWindow.Diagnostics.vb",
                                  "ManagerSnapshotInputs.vb", "ManagerInstalledParts.vb"}).ToArray()
        ' ticket FMSWIN-0402 (13-E3): the kit account page reuses ExchangeText.CopyFingerprintButton() for acc-copy-fingerprint
        allowed = allowed.Concat({"ExchangeAccountPage.vb"}).ToArray()
        ' tickets FMSWIN-0404 / FMSWIN-0472 / FMSWIN-0473 (stage 15): Core/ServerAdmin, kit server window/pages/dialogs and opener
        allowed = allowed.Concat({"ExchangeHostSettings.vb", "ExchangeRunController.vb", "ExchangeNetworkSettings.vb",
                                  "ExchangeCertificateService.vb", "ExchangeServiceController.vb", "ExchangeVisibilityCheck.vb",
                                  "ExchangeAccountOps.vb", "ExchangeInvitationOps.vb", "ExchangeRemoteAdminSettings.vb",
                                  "ExchangeServerRows.vb", "IServerSetupDialogs.vb", "FormsServerSetupDialogs.vb",
                                  "ServerAdminContext.vb", "ServerWindowSpec.vb", "ExchangePage.vb",
                                  "ExchangeNetworkPage.vb", "ExchangeAccountsPage.vb", "ExchangeDevicesPage.vb",
                                  "ExchangeInvitationsPage.vb", "PortRangeEditor.vb", "MainWindow.ServerWindow.vb",
                                  "ServerSetupDialog.vb", "HandOverDialogs.vb", "ServerDialogs.vb",
                                  "AccountDialog.vb", "LimitsDialog.vb", "InvitationDialogs.vb",
                                  "LocalAccountPickerDialog.vb", "ExchangeRemoteAdminPage.vb",
                                  "RemoteExchangePage.vb", "RemoteExchangeContext.vb",
                                  "RemoteDialogs.vb"}).ToArray()
        For Each p As String In ExchangeTestSupport.CompanionSources()
            Dim name As String = Path.GetFileName(p)
            If name.StartsWith("Localization.", StringComparison.Ordinal) OrElse allowed.Contains(name) Then Continue For
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(p))
            ' The load sampler (a debug-logging study) is told the server's process name and nothing more: reading that
            ' constant starts, installs and configures nothing. Any other member in Program.vb is still refused.
            If name = "Program.vb" Then code = Regex.Replace(code, "\bExchangeProcess\.ProcessName\b", "")
            Assert.False(Regex.IsMatch(code, "\bExchange(Process|Service|Firewall|Settings|Text|Elevation)\b"),
                         name & " reaches into the exchange server - Program, the main window and autostart must not (no autostart, 133 section 3)")
        Next
    End Sub

    <Fact>
    Public Sub The_exchange_server_is_never_registered_for_autostart()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\AutostartManager.vb"))
        Assert.DoesNotContain("exchange", code, StringComparison.OrdinalIgnoreCase)
    End Sub

    ' --- plaintext, clipboard, name ---------------------------------------------------------------------

    <Fact>
    Public Sub No_log_call_in_the_exchange_sources_can_carry_output_or_a_password()
        For Each p As String In ExchangeTestSupport.CompanionSources()
            Dim name As String = Path.GetFileName(p)
            If Not name.StartsWith("Exchange", StringComparison.Ordinal) AndAlso Not name.StartsWith("Share_Settings_Form.Exchange", StringComparison.Ordinal) Then Continue For
            Dim lines As String() = ExchangeTestSupport.CodeOnly(File.ReadAllText(p)).Split({vbLf}, StringSplitOptions.None)
            For Each line As String In lines
                If Not line.Contains("AppFileLogger.") Then Continue For
                For Each secret As String In {"StdOut", "StdErr", "Plaintext", "stdin", "EnteredPassword", "pwd"}
                    Assert.False(line.IndexOf(secret, StringComparison.Ordinal) >= 0, name & ": a log call mentions " & secret & ": " & line.Trim())
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_clipboard_is_reached_only_through_the_one_door()
        For Each file As String In {"Ui\Dialogs\Server\HandOverDialogs.vb", "Ui\Pages\Server\ExchangePage.vb",
                                    "Ui\Pages\Server\ExchangeAccountsPage.vb", "Ui\Dialogs\Server\ServerSetupDialog.vb",
                                    "Ui\Dialogs\Server\AccountDialog.vb"}
            Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(file))
            Assert.DoesNotContain("Clipboard.", code.Replace("SecureClipboard.", ""))
        Next
    End Sub

    ''' <summary>The name is Latin and comes from ProductNames only: no table row, no code literal spells it
    ''' (the firewall rule's frozen anchor is the one literal, and it is a rule name, not text a person reads).</summary>
    Private Const Anchor As String = "FastMediaSorter Media Exchange Server"

    <Fact>
    Public Sub The_name_is_never_spelled_in_a_table_or_a_caption_literal()
        Dim name As String = ProductNames.ExchangeServer
        Dim offenders As New List(Of String)()
        For Each entry In Localization.All
            Dim candidates As New List(Of String)()
            candidates.Add(entry.Key)
            If entry.Value IsNot Nothing Then candidates.AddRange(entry.Value)
            For Each text As String In candidates
                If text IsNot Nothing AndAlso text.Contains(name) Then offenders.Add("table: " & text.Substring(0, Math.Min(60, text.Length)))
            Next
        Next
        For Each p As String In ExchangeTestSupport.CompanionSources()
            If Path.GetFileName(p).StartsWith("Localization.", StringComparison.Ordinal) Then Continue For
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(p)).Replace(Anchor, "")
            If code.Contains(name) Then offenders.Add(Path.GetFileName(p))
        Next
        Assert.True(offenders.Count = 0, "The name is spelled by hand: " & String.Join("; ", offenders.Take(10)))
        Assert.Equal(name, ExchangeText.Title())
        Assert.Equal("FastMediaSorter " & name, ExchangeFirewall.RuleName)
    End Sub

    <Fact>
    Public Sub The_tray_item_follows_status_is_refreshed_on_opening_and_hidden_without_the_component()
        Dim tray As String = ExchangeTestSupport.ReadSource("TrayContext.vb")
        Dim exchange As Integer = tray.IndexOf("menu.Items.Add(miExchange)", StringComparison.Ordinal)
        Dim description As Integer = tray.IndexOf("menu.Items.Add(miDesc)", StringComparison.Ordinal)
        Assert.True(exchange > 0 AndAlso description > exchange, "the exchange item must precede Description")
        Assert.Contains("AddHandler menu.Opening, AddressOf OnTrayMenuOpening", tray)
        Dim applyBody As String = ExchangeTestSupport.MethodBody(tray, "Friend Shared Sub ApplyTrayMenu(")
        Assert.Contains("snapshot.ExchangeServerInstalled", applyBody)
        Assert.Contains("ExchangeText.TrayItem(snapshot.ExchangeServerKind)", applyBody)
        Assert.DoesNotContain("ExchangeProcess.Start", applyBody)
        ' Exit stops what this session started, unless the person asked to keep it.
        Assert.Contains("ExchangeProcess.StopStartedOnExit(exSettings.KeepRunningOnExit)", tray)
    End Sub

    ''' <summary>The tray menu is one sibling set, and its rule is "none" (ICON-RENDER 0.25 section 25, ticket L0325
    ''' A-7): no item draws a glyph; the exchange mark stays on titles and the tray icon.</summary>
    <Fact>
    Public Sub No_tray_menu_item_draws_a_glyph()
        Dim tray As String = ExchangeTestSupport.ReadSource("TrayContext.vb")
        Assert.DoesNotContain("GlyphRenderer.Render(", tray)
        Assert.DoesNotMatch(New Regex("\.Image\s*=", RegexOptions.None), tray)
    End Sub

    <Fact>
    Public Sub The_tray_snapshot_reader_logs_failures()
        Dim inputsSrc As String = ExchangeTestSupport.ReadSource("Core\ManagerSnapshotInputs.vb")
        Assert.Contains("AppFileLogger.LogException", inputsSrc)
    End Sub

    <Fact>
    Public Sub The_companion_log_names_its_build_in_the_session_header_and_after_a_rotation()
        Dim version As String = AppFileLogger.VersionText()
        Assert.False(String.IsNullOrWhiteSpace(version))
        Dim logger As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\AppFileLogger.vb"))
        Assert.Contains("""; version="" & VersionText()", logger)
        ' DiagnosticSessionLog keeps the head (carrying the session header) when compacting, and every new session writes the header.
        Assert.Contains("New DiagnosticSessionLog(", logger)
        Assert.Contains("acquiredSessionLog.WriteInfo(_sessionHeader)", logger)
    End Sub

    <Fact>
    Public Sub Account_connection_string_follows_device_exchange_5_5()
        Dim pin As String = "SHA256:" & New String("A"c, 43)
        Dim pinned As New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(),
            "dev-1", "W25", "sza", "127.0.0.1:22022", ExchangeCertificateKind.Pinned, pin, "exchange.example.org:22022")

        Dim built = ExchangeAccountPage.BuildConnectionString(pinned, "", "")
        Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Made, built.Outcome)
        Dim parsed = ExchangeConnectionString.Parse(built.Text)
        Assert.True(parsed.Succeeded)
        Assert.Equal("exchange.example.org:22022", parsed.Value.Endpoint)
        Assert.Equal(pin, parsed.Value.Fingerprint)
        Assert.Equal("", parsed.Value.Name)
        Assert.Equal("", parsed.Value.Login)
        Assert.Equal("", parsed.Value.Invitation)

        Dim withHints = ExchangeAccountPage.BuildConnectionString(pinned, "Home Server", "Bob")
        Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Made, withHints.Outcome)
        Dim parsedHints = ExchangeConnectionString.Parse(withHints.Text)
        Assert.True(parsedHints.Succeeded)
        Assert.Equal("Home Server", parsedHints.Value.Name)
        Assert.Equal("bob", parsedHints.Value.Login)
        Assert.Equal("", parsedHints.Value.Invitation)

        Dim platform As New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(),
            "dev-1", "W25", "sza", "exchange.example.org:22022", ExchangeCertificateKind.CaSigned, pin, "exchange.example.org:22022")
        Dim caBuilt = ExchangeAccountPage.BuildConnectionString(platform, "", "")
        Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Made, caBuilt.Outcome)
        Assert.Equal("", ExchangeConnectionString.Parse(caBuilt.Text).Value.Fingerprint)

        For Each bad As String In {"", "   ", "127.0.0.1:22022", "[::1]:22022", "localhost:22022", "0.0.0.0:22022", "[::]:22022", "not-an-endpoint"}
            Assert.False(ExchangeAccountPage.HasAnnouncedEndpoint(bad))
            Dim noEp As New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", Array.Empty(Of String)(),
                "dev-1", "W25", "sza", "exchange.example.org:22022", ExchangeCertificateKind.Pinned, pin, bad)
            Dim refused = ExchangeAccountPage.BuildConnectionString(noEp, "", "")
            Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Refused, refused.Outcome)
            Assert.Equal("", refused.Text)
        Next

        Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Refused, ExchangeAccountPage.BuildConnectionString(Nothing, "", "").Outcome)
        Dim signedOut As New ExchangeDeviceStatus(False, ExchangeAgentState.NotConfigured, "", Array.Empty(Of String)(),
            "", "", "", "", ExchangeCertificateKind.None, "", "exchange.example.org:22022")
        Assert.Equal(ExchangeProcess.ConnectionStringOutcome.Refused, ExchangeAccountPage.BuildConnectionString(signedOut, "", "").Outcome)
    End Sub

End Class
