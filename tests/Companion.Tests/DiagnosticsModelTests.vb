Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Reflection
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The Share Manager's task list and "is everything working" checks (ticket FMSWIN-0379, phase P1), pure: plain values
''' in, lines out. Fixes the verdict of every check (a value that was not read is never "works"), the gate-off lists
''' of the task list, the three verdict words, the envelope's member names and order, and that a PIN, a password, an
''' operation's name or a path planted in a reading never reaches the JSON. No window, no worker, no registry, no file.
''' Texts are checked in Russian, the table's key language, so they do not depend on the machine's language.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class DiagnosticsModelTests
    Implements IDisposable

    Private Const Pin As String = "4711"
    Private Const Password As String = "hunter2"
    Private Const SecretName As String = "Secret Folder Backup"
    Private Const SecretFolder As String = "C:\Users\bob\x"

    Private ReadOnly _savedCode As String
    Private Shared ReadOnly Cyrillic As New Regex("[\u0400-\u04FF]")

    Public Sub New()
        _savedCode = Localization.CurrentCode
        Localization.CurrentCode = "ru"
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Localization.CurrentCode = _savedCode
    End Sub

    ' --- builders -----------------------------------------------------------------------------------------

    ''' <summary>Every part installed and every reading a good one: ten lines, all "works".</summary>
    Private Shared Function AllWorking() As DiagnosticReadings
        Dim r As New DiagnosticReadings With {
            .AutostartOn = True, .ArmedOperations = 1,
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True, .WorkerAnswered = True,
            .SftpRunning = True, .Port = 2222, .PortVerdict = PortVerdict.Open,
            .ScheduledInstalled = True, .OperationsRead = True, .PausedRead = False, .FileDoPresent = True,
            .AccountOffered = True, .AccountConfigured = True, .AccountState = ExchangeAgentState.Online,
            .ExchangeServerInstalled = True, .ExchangeServerKind = ExchangeRunKind.ServiceRunning}
        r.Operations.Add(New DiagnosticOperationReading With {.Name = "Nightly", .NeedsFileDo = True})
        Return r
    End Function

    Private Shared Function SftpOnly() As DiagnosticReadings
        Return New DiagnosticReadings With {
            .AutostartOn = True, .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True,
            .WorkerAnswered = True, .SftpRunning = True, .Port = 2222, .PortVerdict = PortVerdict.Open}
    End Function

    Private Shared Function SchedulesOnly() As DiagnosticReadings
        Return New DiagnosticReadings With {
            .AutostartOn = True, .ScheduledInstalled = True, .OperationsRead = True, .PausedRead = False}
    End Function

    Private Shared Function One(lines As List(Of DiagnosticLine), check As DiagnosticCheck) As DiagnosticLine
        Return lines.Single(Function(l) l.Check = check)
    End Function

    Private Shared Function Operation(name As String, failed As Boolean, Optional reason As String = "",
                                      Optional needsFileDo As Boolean = False) As DiagnosticOperationReading
        Return New DiagnosticOperationReading With {
            .Name = name, .LastRunFailed = failed, .Reason = reason, .NeedsFileDo = needsFileDo}
    End Function

    Private Shared Function Envelope(lines As IEnumerable(Of DiagnosticLine)) As String
        Return DiagnosticsModel.ToEnvelopeJson(lines, "26.11.24.1000", "user",
                                               New DateTime(2026, 11, 24, 10, 30, 5, DateTimeKind.Utc), "Windows 11", "x64", "ru")
    End Function

    ' --- the verdict words and the tokens -------------------------------------------------------------------

    <Fact>
    Public Sub The_three_verdict_words_are_exactly_the_agreed_ones()
        Assert.Equal("Работает", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.Works))
        Assert.Equal("Не работает", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.Fails))
        Assert.Equal("Не удалось проверить", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.NotChecked))
    End Sub

    <Fact>
    Public Sub The_verdict_words_translate()
        Localization.CurrentCode = "en"
        Assert.Equal("Works", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.Works))
        Assert.Equal("Does not work", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.Fails))
        Assert.Equal("Could not check", DiagnosticsModel.VerdictCaption(DiagnosticVerdict.NotChecked))
    End Sub

    <Fact>
    Public Sub Tokens_are_stable_english_words()
        Assert.Equal("works", DiagnosticsModel.VerdictToken(DiagnosticVerdict.Works))
        Assert.Equal("fails", DiagnosticsModel.VerdictToken(DiagnosticVerdict.Fails))
        Assert.Equal("not-checked", DiagnosticsModel.VerdictToken(DiagnosticVerdict.NotChecked))
        Assert.Equal(New String() {"background", "sftp", "schedules", "exchange-account", "exchange-server"},
                     [Enum].GetValues(GetType(DiagnosticPart)).Cast(Of DiagnosticPart)().Select(Function(p) DiagnosticsModel.PartToken(p)).ToArray())
        Assert.Equal(New String() {"autostart", "server-features", "worker", "listener", "firewall", "internet",
                                   "schedule-paused", "operation-last-run", "filedo", "account", "local-exchange-server"},
                     [Enum].GetValues(GetType(DiagnosticCheck)).Cast(Of DiagnosticCheck)().Select(Function(c) DiagnosticsModel.CheckToken(c)).ToArray())
    End Sub

    <Fact>
    Public Sub Every_part_task_and_action_has_a_caption()
        For Each part As DiagnosticPart In [Enum].GetValues(GetType(DiagnosticPart))
            Assert.False(String.IsNullOrWhiteSpace(DiagnosticsModel.PartTitle(part)), part.ToString())
        Next
        For Each kind As DiagnosticTaskKind In [Enum].GetValues(GetType(DiagnosticTaskKind))
            Assert.False(String.IsNullOrWhiteSpace(DiagnosticsModel.TaskCaption(kind)), kind.ToString())
        Next
        For Each action As DiagnosticAction In [Enum].GetValues(GetType(DiagnosticAction))
            If action = DiagnosticAction.None Then
                Assert.Equal("", DiagnosticsModel.ActionCaption(action))
            Else
                Assert.False(String.IsNullOrWhiteSpace(DiagnosticsModel.ActionCaption(action)), action.ToString())
            End If
        Next
    End Sub

    ' --- the task list (table 3.1) --------------------------------------------------------------------------

    <Fact>
    Public Sub Tasks_follow_the_table_order()
        Dim inputs As New DiagnosticTaskInputs With {
            .SftpInstalled = True, .ScheduledInstalled = True, .AccountOffered = True,
            .ExchangeServerInstalled = True, .LiveOffered = True}
        Dim tasks As List(Of DiagnosticTask) = DiagnosticsModel.Tasks(inputs)
        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.OpenFolderOnPhone, DiagnosticTaskKind.ScheduleFolder,
                                               DiagnosticTaskKind.ConnectToExchange, DiagnosticTaskKind.SetUpExchangeServer,
                                               DiagnosticTaskKind.Broadcast, DiagnosticTaskKind.ReplaySetup,
                                               DiagnosticTaskKind.PhoneCannotConnect},
                     tasks.Select(Function(t) t.Kind).ToArray())
        For Each t As DiagnosticTask In tasks
            Assert.Equal(DiagnosticsModel.TaskCaption(t.Kind), t.Caption)
        Next
        Assert.Equal("Открыть папку на телефоне", tasks(0).Caption)
    End Sub

    <Fact>
    Public Sub A_task_whose_part_is_not_installed_is_not_listed()
        Assert.Empty(DiagnosticsModel.Tasks(Nothing))
        Assert.Empty(DiagnosticsModel.Tasks(New DiagnosticTaskInputs()))

        Dim sftp As List(Of DiagnosticTask) = DiagnosticsModel.Tasks(New DiagnosticTaskInputs With {.SftpInstalled = True})
        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.OpenFolderOnPhone, DiagnosticTaskKind.ReplaySetup,
                                               DiagnosticTaskKind.PhoneCannotConnect}, sftp.Select(Function(t) t.Kind).ToArray())

        Dim server As List(Of DiagnosticTask) = DiagnosticsModel.Tasks(New DiagnosticTaskInputs With {.ExchangeServerInstalled = True})
        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.SetUpExchangeServer, DiagnosticTaskKind.ReplaySetup},
                     server.Select(Function(t) t.Kind).ToArray())

        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.ScheduleFolder},
                     DiagnosticsModel.Tasks(New DiagnosticTaskInputs With {.ScheduledInstalled = True}).Select(Function(t) t.Kind).ToArray())
        ' the account and the broadcast have no welcome to replay
        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.ConnectToExchange},
                     DiagnosticsModel.Tasks(New DiagnosticTaskInputs With {.AccountOffered = True}).Select(Function(t) t.Kind).ToArray())
        Assert.Equal(New DiagnosticTaskKind() {DiagnosticTaskKind.Broadcast},
                     DiagnosticsModel.Tasks(New DiagnosticTaskInputs With {.LiveOffered = True}).Select(Function(t) t.Kind).ToArray())
    End Sub

    ' --- the checks: shape, order, gates ----------------------------------------------------------------------

    <Fact>
    Public Sub Everything_good_gives_ten_working_lines_in_the_part_order()
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(AllWorking())
        Assert.Equal(10, lines.Count)
        Assert.All(lines, Sub(l) Assert.Equal(DiagnosticVerdict.Works, l.Verdict))
        Assert.All(lines, Sub(l) Assert.Equal(DiagnosticAction.None, l.Action))
        Assert.All(lines, Sub(l) Assert.Equal("", l.ActionText))
        Dim parts As DiagnosticPart() = lines.Select(Function(l) l.Part).ToArray()
        For i As Integer = 1 To parts.Length - 1
            Assert.True(parts(i) >= parts(i - 1), "a part must not repeat out of order")
        Next
        Assert.Equal(DiagnosticPart.Background, parts(0))
        Assert.Equal(DiagnosticPart.ExchangeServer, parts(parts.Length - 1))
    End Sub

    <Fact>
    Public Sub A_part_that_is_not_installed_or_offered_has_no_line()
        Dim r As DiagnosticReadings = AllWorking()
        r.SftpInstalled = False
        r.ScheduledInstalled = False
        r.AccountOffered = False
        r.ExchangeServerInstalled = False
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r)
        Assert.Equal(1, lines.Count)
        Assert.Equal(DiagnosticCheck.Autostart, lines(0).Check)
        Assert.Empty(DiagnosticsModel.Checks(Nothing))
    End Sub

    <Fact>
    Public Sub Nothing_read_never_says_works()
        Dim r As New DiagnosticReadings With {
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True,
            .ScheduledInstalled = True, .AccountOffered = True, .AccountConfigured = True,
            .ExchangeServerInstalled = True}
        ' AutostartOn, PausedRead, FileDoPresent, AccountState stay unread; the worker did not answer, the scheduled
        ' records were not read and the exchange server's state is Unreadable. The server-features flag is a plain
        ' reading (not nullable), so its own line is the one that may say "works".
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r).Where(Function(l) l.Check <> DiagnosticCheck.ServerFeatures).ToList()
        Assert.NotEmpty(lines)
        Assert.All(lines, Sub(l) Assert.Equal(DiagnosticVerdict.NotChecked, l.Verdict))
        Assert.Contains(lines, Function(l) l.Check = DiagnosticCheck.Autostart)
        Assert.Contains(lines, Function(l) l.Check = DiagnosticCheck.Account)
        Assert.Contains(lines, Function(l) l.Check = DiagnosticCheck.SchedulePaused)
        Assert.Contains(lines, Function(l) l.Check = DiagnosticCheck.LocalExchangeServer)
    End Sub

    ' --- background ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub Autostart_unread_is_could_not_check()
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(New DiagnosticReadings())
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Autostart).Verdict)
    End Sub

    <Fact>
    Public Sub Autostart_on_works()
        Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(New DiagnosticReadings With {.AutostartOn = True}), DiagnosticCheck.Autostart)
        Assert.Equal(DiagnosticVerdict.Works, line.Verdict)
        Assert.Equal(DiagnosticPart.Background, line.Part)
    End Sub

    <Fact>
    Public Sub Autostart_off_with_armed_operations_fails_and_offers_the_switch()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.AutostartOn = False
        r.ArmedOperations = 2
        Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Autostart)
        Assert.Equal(DiagnosticVerdict.Fails, line.Verdict)
        Assert.Equal(DiagnosticAction.EnableAutostart, line.Action)
        Assert.Equal("Включить запуск при входе", line.ActionText)
        Assert.Contains("2", line.Reason)
    End Sub

    <Fact>
    Public Sub Autostart_off_with_nothing_armed_works()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.AutostartOn = False
        r.ArmedOperations = 0
        Assert.Equal(DiagnosticVerdict.Works, One(DiagnosticsModel.Checks(r), DiagnosticCheck.Autostart).Verdict)
        r.ArmedOperations = -3
        Assert.Equal(DiagnosticVerdict.Works, One(DiagnosticsModel.Checks(r), DiagnosticCheck.Autostart).Verdict)
    End Sub

    <Fact>
    Public Sub Autostart_off_with_the_operations_unread_is_could_not_check()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.AutostartOn = False
        r.OperationsRead = False
        r.ArmedOperations = 5
        Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Autostart)
        Assert.Equal(DiagnosticVerdict.NotChecked, line.Verdict)
        Assert.Equal(DiagnosticAction.None, line.Action)
    End Sub

    <Fact>
    Public Sub Autostart_off_without_a_scheduler_counts_what_it_was_given()
        Dim r As New DiagnosticReadings With {.AutostartOn = False, .ScheduledInstalled = False, .ArmedOperations = 3}
        Assert.Equal(DiagnosticVerdict.Fails, One(DiagnosticsModel.Checks(r), DiagnosticCheck.Autostart).Verdict)
    End Sub

    ' --- folders for the phone -----------------------------------------------------------------------------

    <Fact>
    Public Sub Server_features_off_is_neutral_and_the_rest_waits_for_them()
        Dim r As DiagnosticReadings = SftpOnly()
        r.ServerFeaturesOn = False
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r).Where(Function(l) l.Part = DiagnosticPart.Sftp).ToList()
        Assert.Equal(New DiagnosticCheck() {DiagnosticCheck.ServerFeatures, DiagnosticCheck.Worker,
                                            DiagnosticCheck.Listener, DiagnosticCheck.Firewall},
                     lines.Select(Function(l) l.Check).ToArray())
        Assert.Equal(DiagnosticVerdict.NotChecked, lines(0).Verdict)
        Assert.Equal(DiagnosticAction.EnableServerFeatures, lines(0).Action)
        Assert.All(lines.Skip(1), Sub(l) Assert.Equal(DiagnosticVerdict.NotChecked, l.Verdict))
    End Sub

    <Fact>
    Public Sub A_missing_worker_fails_and_nothing_after_it_is_checked()
        Dim r As DiagnosticReadings = SftpOnly()
        r.WorkerAvailable = False
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r)
        Dim worker As DiagnosticLine = One(lines, DiagnosticCheck.Worker)
        Assert.Equal(DiagnosticVerdict.Fails, worker.Verdict)
        Assert.Equal(DiagnosticAction.WorkerDetails, worker.Action)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Listener).Verdict)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Firewall).Verdict)
    End Sub

    <Fact>
    Public Sub A_refusal_fails_the_worker_with_the_refusals_own_sentence_in_the_window()
        Dim r As DiagnosticReadings = SftpOnly()
        r.Refusal = "  the worker speaks version 9  "
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r)
        Dim worker As DiagnosticLine = One(lines, DiagnosticCheck.Worker)
        Assert.Equal(DiagnosticVerdict.Fails, worker.Verdict)
        Assert.Equal("the worker speaks version 9", worker.Reason)
        Assert.DoesNotContain("version 9", worker.ReportReason)
        Assert.Equal(DiagnosticAction.WorkerDetails, worker.Action)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Listener).Verdict)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Firewall).Verdict)
    End Sub

    <Fact>
    Public Sub A_worker_that_did_not_answer_is_could_not_check_never_works()
        Dim r As DiagnosticReadings = SftpOnly()
        r.WorkerAnswered = False
        r.SftpRunning = True
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Worker).Verdict)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Listener).Verdict)
        Assert.Equal(DiagnosticVerdict.NotChecked, One(lines, DiagnosticCheck.Firewall).Verdict)
    End Sub

    <Fact>
    Public Sub The_listener_reading_decides_the_listener_line()
        Dim running As DiagnosticLine = One(DiagnosticsModel.Checks(SftpOnly()), DiagnosticCheck.Listener)
        Assert.Equal(DiagnosticVerdict.Works, running.Verdict)
        Assert.Contains("2222", running.Reason)

        Dim noPort As DiagnosticReadings = SftpOnly()
        noPort.Port = 0
        Assert.Equal("Сервер принимает подключения.", One(DiagnosticsModel.Checks(noPort), DiagnosticCheck.Listener).Reason)

        Dim stopped As DiagnosticReadings = SftpOnly()
        stopped.SftpRunning = False
        Dim stoppedLine As DiagnosticLine = One(DiagnosticsModel.Checks(stopped), DiagnosticCheck.Listener)
        Assert.Equal(DiagnosticVerdict.Fails, stoppedLine.Verdict)
        Assert.Equal(DiagnosticAction.RevealNetworkPort, stoppedLine.Action)
        Assert.Contains("2222", stoppedLine.Reason)
    End Sub

    <Theory>
    <InlineData(False, False, False, False, "", "server-features", "not-checked")>
    <InlineData(True, True, False, False, "", "listener", "not-checked")>
    <InlineData(True, True, True, True, "", "listener", "works")>
    <InlineData(True, True, True, False, "", "listener", "fails")>
    <InlineData(True, True, False, False, "port busy", "listener", "fails")>
    Public Sub Personal_mode_listener_states_follow_whether_local_server_was_switched_on_or_failed(
            featuresOn As Boolean, personalActive As Boolean, strictOn As Boolean,
            sftpRunning As Boolean, portWarning As String,
            expectedCheck As String, expectedVerdict As String)
        Dim r As DiagnosticReadings = SftpOnly()
        r.ServerFeaturesOn = featuresOn
        r.PersonalCircleActive = personalActive
        r.StrictServerFeaturesOn = strictOn
        r.SftpRunning = sftpRunning
        r.PortWarning = portWarning
        Dim line As DiagnosticLine = DiagnosticsModel.Checks(r).Single(Function(l) String.Equals(DiagnosticsModel.CheckToken(l.Check), expectedCheck, StringComparison.Ordinal))
        Assert.Equal(expectedVerdict, DiagnosticsModel.VerdictToken(line.Verdict))
        If personalActive AndAlso Not strictOn AndAlso Not sftpRunning AndAlso portWarning.Length = 0 Then
            Assert.Equal("Не нужен: устройства подключаются через сервер обмена.", line.Reason)
            Assert.Equal(DiagnosticAction.None, line.Action)
        End If
    End Sub

    <Fact>
    Public Sub A_port_warning_wins_over_running_and_shows_its_sentence_only_in_the_window()
        Dim r As DiagnosticReadings = SftpOnly()
        r.PortWarning = " port 2222 is taken by another program "
        Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Listener)
        Assert.Equal(DiagnosticVerdict.Fails, line.Verdict)
        Assert.Equal("port 2222 is taken by another program", line.Reason)
        Assert.DoesNotContain("another program", line.ReportReason)
        Assert.Equal(DiagnosticAction.RevealNetworkPort, line.Action)
    End Sub

    <Fact>
    Public Sub The_firewall_line_follows_the_port_verdict_only_while_the_server_runs()
        Dim cases = {
            (PortVerdict.Open, DiagnosticVerdict.Works, DiagnosticAction.None),
            (PortVerdict.Blocked, DiagnosticVerdict.Fails, DiagnosticAction.PortRepair),
            (PortVerdict.Unknown, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (PortVerdict.NotListening, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (PortVerdict.NotChecked, DiagnosticVerdict.NotChecked, DiagnosticAction.None)}
        For Each c In cases
            Dim r As DiagnosticReadings = SftpOnly()
            r.PortVerdict = c.Item1
            Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Firewall)
            Assert.True(c.Item2 = line.Verdict, $"{c.Item1}: verdict {line.Verdict}")
            Assert.True(c.Item3 = line.Action, $"{c.Item1}: action {line.Action}")
        Next
        Dim stopped As DiagnosticReadings = SftpOnly()
        stopped.SftpRunning = False
        stopped.PortVerdict = PortVerdict.Blocked
        Assert.Equal(DiagnosticVerdict.NotChecked, One(DiagnosticsModel.Checks(stopped), DiagnosticCheck.Firewall).Verdict)
    End Sub

    <Fact>
    Public Sub The_internet_line_is_the_own_button_and_the_report_gets_the_models_sentence()
        Dim works As DiagnosticLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.Works, "")
        Assert.Equal(DiagnosticPart.Sftp, works.Part)
        Assert.Equal(DiagnosticCheck.Internet, works.Check)
        Assert.Equal(DiagnosticVerdict.Works, works.Verdict)
        Assert.Equal(DiagnosticAction.None, works.Action)
        Assert.Equal(works.ReportReason, works.Reason)

        Dim fails As DiagnosticLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.Fails, "  check-host said 203.0.113.9:2222 closed  ")
        Assert.Equal(DiagnosticVerdict.Fails, fails.Verdict)
        Assert.Equal(DiagnosticAction.InternetInstructions, fails.Action)
        Assert.Equal("check-host said 203.0.113.9:2222 closed", fails.Reason)
        Assert.DoesNotContain("203.0.113.9", fails.ReportReason)

        Dim unknown As DiagnosticLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.NotChecked, Nothing)
        Assert.Equal(DiagnosticVerdict.NotChecked, unknown.Verdict)
        Assert.Equal(DiagnosticAction.None, unknown.Action)
        Assert.Equal(unknown.ReportReason, unknown.Reason)
    End Sub

    ' --- scheduled operations ------------------------------------------------------------------------------

    <Fact>
    Public Sub The_pause_reading_decides_the_pause_line()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.PausedRead = Nothing
        Assert.Equal(DiagnosticVerdict.NotChecked, One(DiagnosticsModel.Checks(r), DiagnosticCheck.SchedulePaused).Verdict)
        r.PausedRead = True
        Dim paused As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.SchedulePaused)
        Assert.Equal(DiagnosticVerdict.Fails, paused.Verdict)
        Assert.Equal(DiagnosticAction.ResumeSchedule, paused.Action)
        Assert.Equal("Возобновить", paused.ActionText)
        r.PausedRead = False
        Assert.Equal(DiagnosticVerdict.Works, One(DiagnosticsModel.Checks(r), DiagnosticCheck.SchedulePaused).Verdict)
    End Sub

    <Fact>
    Public Sub Unread_operations_give_one_could_not_check_line_and_no_guess()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.OperationsRead = False
        r.Operations.Add(Operation("Nightly", failed:=True, needsFileDo:=True))
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r).Where(Function(l) l.Part = DiagnosticPart.Schedules).ToList()
        Assert.Equal(2, lines.Count)
        Dim run As DiagnosticLine = One(lines, DiagnosticCheck.OperationLastRun)
        Assert.Equal(DiagnosticVerdict.NotChecked, run.Verdict)
        Assert.DoesNotContain(lines, Function(l) l.Check = DiagnosticCheck.FileDo)
    End Sub

    <Fact>
    Public Sub No_operations_gives_only_the_pause_line()
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(SchedulesOnly()).Where(Function(l) l.Part = DiagnosticPart.Schedules).ToList()
        Assert.Equal(1, lines.Count)
        Assert.Equal(DiagnosticCheck.SchedulePaused, lines(0).Check)
    End Sub

    <Fact>
    Public Sub Operations_without_a_failure_give_one_summary_line()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.Operations.Add(Operation("A", failed:=False))
        r.Operations.Add(Operation("B", failed:=False))
        Dim runs As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r).Where(Function(l) l.Check = DiagnosticCheck.OperationLastRun).ToList()
        Assert.Equal(1, runs.Count)
        Assert.Equal(DiagnosticVerdict.Works, runs(0).Verdict)
        Assert.Equal("Операций: 2. В последнем запуске сбоев нет.", runs(0).Reason)
    End Sub

    <Fact>
    Public Sub A_failed_operation_gets_its_own_line_numbered_by_its_place_in_the_list()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.Operations.Add(Operation("Fine", failed:=False))
        r.Operations.Add(Operation("Broken", failed:=True, reason:="the destination is full"))
        r.Operations.Add(Operation("", failed:=True))
        Dim runs As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r).Where(Function(l) l.Check = DiagnosticCheck.OperationLastRun).ToList()
        Assert.Equal(3, runs.Count)

        ' the window shows the name and the reading's own sentence, the report the number and the fixed sentence
        Assert.Equal(DiagnosticVerdict.Fails, runs(0).Verdict)
        Assert.Equal(DiagnosticAction.ScheduledJournal, runs(0).Action)
        Assert.Equal("«Broken»: последний запуск", runs(0).Title)
        Assert.Equal("Операция 2: последний запуск", runs(0).ReportTitle)
        Assert.Equal("the destination is full", runs(0).Reason)
        Assert.Equal("Последний запуск не удался. Откройте журнал, чтобы увидеть подробности.", runs(0).ReportReason)

        ' no name: the window shows the number too; no reason: the fixed sentence
        Assert.Equal("Операция 3: последний запуск", runs(1).Title)
        Assert.Equal(runs(1).ReportTitle, runs(1).Title)
        Assert.Equal(runs(1).ReportReason, runs(1).Reason)

        Assert.Equal(DiagnosticVerdict.Works, runs(2).Verdict)
        Assert.Equal("Остальных операций: 1. В последнем запуске сбоев нет.", runs(2).Reason)
    End Sub

    <Fact>
    Public Sub FileDO_is_judged_only_when_an_operation_needs_it()
        Dim without As DiagnosticReadings = SchedulesOnly()
        without.Operations.Add(Operation("A", failed:=False))
        without.FileDoPresent = False
        Assert.DoesNotContain(DiagnosticsModel.Checks(without), Function(l) l.Check = DiagnosticCheck.FileDo)

        Dim needs As DiagnosticReadings = SchedulesOnly()
        needs.Operations.Add(Operation("A", failed:=False, needsFileDo:=True))

        needs.FileDoPresent = Nothing
        Assert.Equal(DiagnosticVerdict.NotChecked, One(DiagnosticsModel.Checks(needs), DiagnosticCheck.FileDo).Verdict)

        needs.FileDoPresent = True
        Assert.Equal(DiagnosticVerdict.Works, One(DiagnosticsModel.Checks(needs), DiagnosticCheck.FileDo).Verdict)

        needs.FileDoPresent = False
        Dim missing As DiagnosticLine = One(DiagnosticsModel.Checks(needs), DiagnosticCheck.FileDo)
        Assert.Equal(DiagnosticVerdict.Fails, missing.Verdict)
        Assert.Equal(DiagnosticAction.RevealScheduled, missing.Action)
    End Sub

    ' --- exchange account and local exchange server ---------------------------------------------------------

    <Fact>
    Public Sub An_account_that_is_not_set_up_is_could_not_check_and_points_to_the_account()
        Dim r As New DiagnosticReadings With {.AccountOffered = True, .AccountConfigured = False}
        Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Account)
        Assert.Equal(DiagnosticVerdict.NotChecked, line.Verdict)
        Assert.Equal(DiagnosticAction.RevealAccount, line.Action)
        Assert.Equal("Учётная запись обмена не настроена.", line.Reason)

        Dim unread As New DiagnosticReadings With {.AccountOffered = True, .AccountConfigured = True}
        Dim unreadLine As DiagnosticLine = One(DiagnosticsModel.Checks(unread), DiagnosticCheck.Account)
        Assert.Equal(DiagnosticVerdict.NotChecked, unreadLine.Verdict)
        Assert.Equal(DiagnosticAction.None, unreadLine.Action)
    End Sub

    <Fact>
    Public Sub Every_account_state_has_its_verdict_and_action()
        Dim cases = {
            (ExchangeAgentState.Online, DiagnosticVerdict.Works, DiagnosticAction.None),
            (ExchangeAgentState.SignInAgain, DiagnosticVerdict.Fails, DiagnosticAction.RevealAccount),
            (ExchangeAgentState.PinMismatch, DiagnosticVerdict.Fails, DiagnosticAction.RevealAccount),
            (ExchangeAgentState.UpdateNeeded, DiagnosticVerdict.Fails, DiagnosticAction.RevealAccount),
            (ExchangeAgentState.Defect, DiagnosticVerdict.Fails, DiagnosticAction.RevealAccount),
            (ExchangeAgentState.Connecting, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (ExchangeAgentState.Reconnecting, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (ExchangeAgentState.Stopped, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (ExchangeAgentState.NotConfigured, DiagnosticVerdict.NotChecked, DiagnosticAction.None)}
        Assert.Equal([Enum].GetValues(GetType(ExchangeAgentState)).Length, cases.Length)
        For Each c In cases
            Dim r As New DiagnosticReadings With {.AccountOffered = True, .AccountConfigured = True, .AccountState = c.Item1}
            Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.Account)
            Assert.True(c.Item2 = line.Verdict, $"{c.Item1}: verdict {line.Verdict}")
            Assert.True(c.Item3 = line.Action, $"{c.Item1}: action {line.Action}")
        Next
    End Sub

    <Fact>
    Public Sub Every_local_exchange_server_state_has_its_verdict_and_action()
        Dim cases = {
            (ExchangeRunKind.RunningConsole, DiagnosticVerdict.Works, DiagnosticAction.None),
            (ExchangeRunKind.ServiceRunning, DiagnosticVerdict.Works, DiagnosticAction.None),
            (ExchangeRunKind.ServiceStarting, DiagnosticVerdict.Works, DiagnosticAction.None),
            (ExchangeRunKind.Stopped, DiagnosticVerdict.Fails, DiagnosticAction.RevealExchangeService),
            (ExchangeRunKind.ServiceStopped, DiagnosticVerdict.Fails, DiagnosticAction.RevealExchangeService),
            (ExchangeRunKind.NotConfigured, DiagnosticVerdict.NotChecked, DiagnosticAction.RevealExchangeService),
            (ExchangeRunKind.ServiceStopping, DiagnosticVerdict.NotChecked, DiagnosticAction.None),
            (ExchangeRunKind.Unreadable, DiagnosticVerdict.NotChecked, DiagnosticAction.None)}
        Assert.Equal([Enum].GetValues(GetType(ExchangeRunKind)).Length, cases.Length)
        For Each c In cases
            Dim r As New DiagnosticReadings With {.ExchangeServerInstalled = True, .ExchangeServerKind = c.Item1}
            Dim line As DiagnosticLine = One(DiagnosticsModel.Checks(r), DiagnosticCheck.LocalExchangeServer)
            Assert.True(c.Item2 = line.Verdict, $"{c.Item1}: verdict {line.Verdict}")
            Assert.True(c.Item3 = line.Action, $"{c.Item1}: action {line.Action}")
        Next
    End Sub

    ' --- the envelope ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_envelope_has_the_agreed_members_in_the_agreed_order()
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(AllWorking())
        Dim json As String = Envelope(lines)
        Using doc As JsonDocument = JsonDocument.Parse(json)
            Dim root As JsonElement = doc.RootElement
            Dim top As New List(Of String)()
            For Each p As JsonProperty In root.EnumerateObject()
                top.Add(p.Name)
            Next
            Assert.Equal(New String() {"schemaVersion", "timestamp", "app", "environment", "checks"}, top.ToArray())
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32())
            Assert.Equal("2026-11-24T10:30:05Z", root.GetProperty("timestamp").GetString())

            Dim app As JsonElement = root.GetProperty("app")
            Dim appNames As New List(Of String)()
            For Each p As JsonProperty In app.EnumerateObject()
                appNames.Add(p.Name)
            Next
            Assert.Equal(New String() {"id", "version", "edition"}, appNames.ToArray())
            Assert.Equal("fms-share-manager", app.GetProperty("id").GetString())
            Assert.Equal("26.11.24.1000", app.GetProperty("version").GetString())
            Assert.Equal("user", app.GetProperty("edition").GetString())

            Dim env As JsonElement = root.GetProperty("environment")
            Dim envNames As New List(Of String)()
            For Each p As JsonProperty In env.EnumerateObject()
                envNames.Add(p.Name)
            Next
            Assert.Equal(New String() {"os", "arch", "locale"}, envNames.ToArray())
            Assert.Equal("Windows 11", env.GetProperty("os").GetString())
            Assert.Equal("x64", env.GetProperty("arch").GetString())
            Assert.Equal("ru", env.GetProperty("locale").GetString())

            Dim checks As JsonElement = root.GetProperty("checks")
            Assert.Equal(lines.Count, checks.GetArrayLength())
            Dim first As JsonElement = checks(0)
            Dim checkNames As New List(Of String)()
            For Each p As JsonProperty In first.EnumerateObject()
                checkNames.Add(p.Name)
            Next
            Assert.Equal(New String() {"part", "check", "verdict", "title", "reason", "action"}, checkNames.ToArray())
            Assert.Equal("background", first.GetProperty("part").GetString())
            Assert.Equal("autostart", first.GetProperty("check").GetString())
            Assert.Equal("works", first.GetProperty("verdict").GetString())
            Assert.Equal("", first.GetProperty("action").GetString())
        End Using
    End Sub

    <Fact>
    Public Sub The_envelope_keeps_the_interface_language_readable_and_carries_the_action_caption()
        Dim r As DiagnosticReadings = SchedulesOnly()
        r.PausedRead = True
        Dim json As String = Envelope(DiagnosticsModel.Checks(r))
        Assert.Contains("Расписание операций", json)
        Assert.DoesNotContain("\u04", json)
        Using doc As JsonDocument = JsonDocument.Parse(json)
            Dim found As Boolean = False
            For Each c As JsonElement In doc.RootElement.GetProperty("checks").EnumerateArray()
                If c.GetProperty("check").GetString() <> "schedule-paused" Then Continue For
                found = True
                Assert.Equal("fails", c.GetProperty("verdict").GetString())
                Assert.Equal("Возобновить", c.GetProperty("action").GetString())
            Next
            Assert.True(found, "the pause line must be in the envelope")
        End Using
    End Sub

    <Fact>
    Public Sub The_timestamp_is_utc_to_the_second()
        Dim local As New DateTime(2026, 11, 24, 12, 0, 7, DateTimeKind.Local)
        Dim expected As String = local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
        Using doc As JsonDocument = JsonDocument.Parse(DiagnosticsModel.ToEnvelopeJson(
                New List(Of DiagnosticLine)(), "1", "user", local, "os", "x64", "ru"))
            Assert.Equal(expected, doc.RootElement.GetProperty("timestamp").GetString())
        End Using
        Using doc As JsonDocument = JsonDocument.Parse(DiagnosticsModel.ToEnvelopeJson(
                Nothing, Nothing, Nothing, New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified), Nothing, Nothing, Nothing))
            Assert.Equal("2026-01-02T03:04:05Z", doc.RootElement.GetProperty("timestamp").GetString())
            Assert.Equal(0, doc.RootElement.GetProperty("checks").GetArrayLength())
            Assert.Equal("", doc.RootElement.GetProperty("app").GetProperty("version").GetString())
        End Using
    End Sub

    ' --- privacy --------------------------------------------------------------------------------------------

    <Fact>
    Public Sub A_planted_pin_password_name_or_path_never_reaches_the_envelope()
        ' a worker that refused with a sentence carrying secrets
        Dim refused As DiagnosticReadings = AllWorking()
        refused.Refusal = $"refused: pin {Pin} {Password} at {SecretFolder}"

        ' a port warning and a failed operation whose name and reason carry them
        Dim warned As DiagnosticReadings = AllWorking()
        warned.PortWarning = $"port busy at {SecretFolder}, pin {Pin}"
        warned.Operations.Clear()
        warned.Operations.Add(Operation(SecretName, failed:=True, reason:=$"cannot read {SecretFolder} with {Password}", needsFileDo:=True))

        Dim refusedLines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(refused)
        Dim warnedLines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(warned)
        warnedLines.Add(DiagnosticsModel.InternetLine(DiagnosticVerdict.Fails, $"closed for {SecretFolder} {Pin}"))

        For Each json As String In {Envelope(refusedLines), Envelope(warnedLines)}
            Assert.DoesNotContain(Pin, json)
            Assert.DoesNotContain(Password, json)
            Assert.DoesNotContain(SecretName, json)
            Assert.DoesNotContain("Secret Folder", json)
            Assert.DoesNotContain("bob", json)
            Assert.DoesNotContain("Users", json)
        Next

        ' the window still shows what the person needs: the reading's own sentence and the operation's name
        Assert.Contains(Pin, One(refusedLines, DiagnosticCheck.Worker).Reason)
        Assert.Contains(SecretFolder, One(warnedLines, DiagnosticCheck.Listener).Reason)
        Dim failedRun As DiagnosticLine = warnedLines.Single(Function(l) l.Check = DiagnosticCheck.OperationLastRun AndAlso l.Verdict = DiagnosticVerdict.Fails)
        Assert.Contains(SecretName, failedRun.Title)
        Assert.Contains(SecretFolder, failedRun.Reason)
        Assert.Equal("Операция 1: последний запуск", failedRun.ReportTitle)
    End Sub

    <Fact>
    Public Sub The_model_takes_plain_values_and_no_source_object()
        Dim forbidden As String() = {"WorkerStatus", "ScheduledOperation", "ExchangeDeviceStatus"}
        Dim flags As BindingFlags = BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance Or BindingFlags.Static Or BindingFlags.DeclaredOnly
        Dim types As Type() = {GetType(DiagnosticsModel), GetType(DiagnosticReadings), GetType(DiagnosticOperationReading),
                               GetType(DiagnosticTaskInputs), GetType(DiagnosticTask), GetType(DiagnosticLine)}
        For Each t As Type In types
            For Each p As PropertyInfo In t.GetProperties(flags)
                AssertNotForbidden(p.PropertyType, forbidden, t.Name & "." & p.Name)
            Next
            For Each m As MethodInfo In t.GetMethods(flags)
                AssertNotForbidden(m.ReturnType, forbidden, t.Name & "." & m.Name)
                For Each prm As ParameterInfo In m.GetParameters()
                    AssertNotForbidden(prm.ParameterType, forbidden, t.Name & "." & m.Name & "(" & prm.Name & ")")
                Next
            Next
        Next

        ' every input member is a plain value: a number, a flag, a word, a state or the list of operation readings
        For Each t As Type In {GetType(DiagnosticReadings), GetType(DiagnosticOperationReading), GetType(DiagnosticTaskInputs)}
            For Each p As PropertyInfo In t.GetProperties(flags)
                Dim pt As Type = p.PropertyType
                Dim plain As Boolean = pt.IsPrimitive OrElse pt = GetType(String) OrElse pt.IsEnum OrElse
                                       Nullable.GetUnderlyingType(pt) IsNot Nothing OrElse pt = GetType(List(Of DiagnosticOperationReading))
                Assert.True(plain, t.Name & "." & p.Name & " is " & pt.Name)
            Next
        Next
    End Sub

    Private Shared Sub AssertNotForbidden(t As Type, forbidden As String(), site As String)
        Assert.False(forbidden.Contains(t.Name), site & " uses " & t.Name)
        If t.IsGenericType Then
            For Each arg As Type In t.GetGenericArguments()
                AssertNotForbidden(arg, forbidden, site)
            Next
        End If
    End Sub

    ' --- translation ----------------------------------------------------------------------------------------

    <Fact>
    Public Sub Every_reachable_text_translates_to_english()
        Localization.CurrentCode = "en"
        Dim readings As New List(Of DiagnosticReadings)()
        readings.Add(AllWorking())
        readings.Add(New DiagnosticReadings With {
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True, .ScheduledInstalled = True,
            .AccountOffered = True, .AccountConfigured = True, .ExchangeServerInstalled = True})

        Dim featuresOff As DiagnosticReadings = SftpOnly()
        featuresOff.ServerFeaturesOn = False
        readings.Add(featuresOff)

        Dim noWorker As DiagnosticReadings = SftpOnly()
        noWorker.WorkerAvailable = False
        readings.Add(noWorker)

        Dim refused As DiagnosticReadings = SftpOnly()
        refused.Refusal = "refused"
        readings.Add(refused)

        Dim silent As DiagnosticReadings = SftpOnly()
        silent.WorkerAnswered = False
        readings.Add(silent)

        Dim warned As DiagnosticReadings = SftpOnly()
        warned.PortWarning = "busy"
        readings.Add(warned)

        Dim stopped As DiagnosticReadings = SftpOnly()
        stopped.SftpRunning = False
        readings.Add(stopped)

        Dim noPort As DiagnosticReadings = SftpOnly()
        noPort.Port = 0
        readings.Add(noPort)

        For Each verdict As PortVerdict In [Enum].GetValues(GetType(PortVerdict))
            Dim r As DiagnosticReadings = SftpOnly()
            r.PortVerdict = verdict
            readings.Add(r)
        Next

        For Each paused As Boolean In {True, False}
            Dim r As DiagnosticReadings = SchedulesOnly()
            r.PausedRead = paused
            r.Operations.Add(Operation("Nightly", failed:=True, needsFileDo:=True))
            r.Operations.Add(Operation("", failed:=True))
            r.Operations.Add(Operation("Weekly", failed:=False))
            r.FileDoPresent = If(paused, True, False)
            readings.Add(r)
        Next

        Dim noFileDo As DiagnosticReadings = SchedulesOnly()
        noFileDo.Operations.Add(Operation("Nightly", failed:=False, needsFileDo:=True))
        readings.Add(noFileDo)

        Dim unreadSchedule As DiagnosticReadings = SchedulesOnly()
        unreadSchedule.OperationsRead = False
        unreadSchedule.PausedRead = Nothing
        unreadSchedule.AutostartOn = False
        readings.Add(unreadSchedule)

        Dim armed As DiagnosticReadings = SchedulesOnly()
        armed.AutostartOn = False
        armed.ArmedOperations = 2
        readings.Add(armed)

        Dim idle As DiagnosticReadings = SchedulesOnly()
        idle.AutostartOn = False
        readings.Add(idle)

        readings.Add(New DiagnosticReadings())
        readings.Add(New DiagnosticReadings With {.AccountOffered = True, .AccountConfigured = False})
        For Each state As ExchangeAgentState In [Enum].GetValues(GetType(ExchangeAgentState))
            readings.Add(New DiagnosticReadings With {.AccountOffered = True, .AccountConfigured = True, .AccountState = state})
        Next
        For Each kind As ExchangeRunKind In [Enum].GetValues(GetType(ExchangeRunKind))
            readings.Add(New DiagnosticReadings With {.ExchangeServerInstalled = True, .ExchangeServerKind = kind})
        Next

        Dim lines As New List(Of DiagnosticLine)()
        For Each r As DiagnosticReadings In readings
            lines.AddRange(DiagnosticsModel.Checks(r))
        Next
        For Each verdict As DiagnosticVerdict In [Enum].GetValues(GetType(DiagnosticVerdict))
            lines.Add(DiagnosticsModel.InternetLine(verdict, ""))
        Next

        Dim texts As New List(Of String)()
        For Each line As DiagnosticLine In lines
            texts.AddRange({line.Title, line.ReportTitle, line.Reason, line.ReportReason, line.ActionText,
                            DiagnosticsModel.PartTitle(line.Part)})
        Next
        For Each verdict As DiagnosticVerdict In [Enum].GetValues(GetType(DiagnosticVerdict))
            texts.Add(DiagnosticsModel.VerdictCaption(verdict))
        Next
        For Each kind As DiagnosticTaskKind In [Enum].GetValues(GetType(DiagnosticTaskKind))
            texts.Add(DiagnosticsModel.TaskCaption(kind))
        Next
        For Each action As DiagnosticAction In [Enum].GetValues(GetType(DiagnosticAction))
            texts.Add(DiagnosticsModel.ActionCaption(action))
        Next

        Assert.NotEmpty(texts)
        For Each text As String In texts
            Assert.False(Cyrillic.IsMatch(text), "an English line still carries the Russian source: " & text)
        Next
    End Sub

    <Fact>
    Public Sub Explicit_block_rule_fails_firewall_check_even_when_stopped_or_features_off()
        Dim stopped As DiagnosticReadings = SftpOnly()
        stopped.SftpRunning = False
        stopped.FirewallBlockRuleFound = True
        Dim stoppedLine As DiagnosticLine = One(DiagnosticsModel.Checks(stopped), DiagnosticCheck.Firewall)
        Assert.Equal(DiagnosticVerdict.Fails, stoppedLine.Verdict)
        Assert.Equal(DiagnosticAction.PortRepair, stoppedLine.Action)

        Dim off As DiagnosticReadings = SftpOnly()
        off.ServerFeaturesOn = False
        off.FirewallBlockRuleFound = True
        Dim offLine As DiagnosticLine = One(DiagnosticsModel.Checks(off), DiagnosticCheck.Firewall)
        Assert.Equal(DiagnosticVerdict.Fails, offLine.Verdict)
        Assert.Equal(DiagnosticAction.PortRepair, offLine.Action)
    End Sub

End Class
