Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Pure facts for slice 10-A1 (<see cref="ManagerSnapshotBuilder"/>, <see cref="ManagerSnapshot"/>,
''' <see cref="ManagerSnapshotService.ForTests"/>). No window, no worker, no registry.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ManagerSnapshotBuilderTests
    Implements IDisposable

    Private ReadOnly _savedCode As String
    Private Shared ReadOnly FixedNow As New DateTime(2026, 11, 26, 14, 2, 0)

    Public Sub New()
        _savedCode = Localization.CurrentCode
        Localization.CurrentCode = "ru"
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Localization.CurrentCode = _savedCode
    End Sub

    Private Shared Function AllWorkingInputs() As ManagerSnapshotInputs
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = True,
            .WorkerAnswered = True,
            .SftpRunning = True,
            .Port = 2222,
            .FolderCount = 3,
            .PortVerdict = PortVerdict.Open,
            .AccountOffered = True,
            .AccountConfigured = True,
            .AccountState = ExchangeAgentState.Online,
            .LiveOffered = True,
            .BroadcastsOffered = True,
            .ScheduledInstalled = True,
            .OperationsRead = True,
            .PausedRead = False,
            .ScheduledCount = 2,
            .ScheduledArmed = 2,
            .EnabledOperations = 2,
            .NextRun = New DateTime(2026, 11, 26, 16, 0, 0),
            .FileDoPresent = True,
            .ExchangeServerInstalled = True,
            .ExchangeServerKind = ExchangeRunKind.ServiceRunning,
            .AutostartOn = True,
            .Counters = New SharingCounters With {
                .Reachable = True,
                .Running = True,
                .Port = 2222,
                .HasStats = True,
                .TotalConnections = 5,
                .FilesServedTotal = 12}}
        inputs.Operations.Add(New DiagnosticOperationReading With {.Name = "Nightly", .NeedsFileDo = True})
        Return inputs
    End Function

    <Fact>
    Public Sub All_working_produces_expected_parts_lines_and_taken_at()
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(AllWorkingInputs(), FixedNow)

        Assert.Equal(FixedNow, snap.TakenAt)
        Assert.Equal(0, snap.FailedCount)
        Assert.False(snap.HasProblem)
        Assert.Equal(OverviewMark.Working, snap.WorstTone)
        Assert.Equal(TrayState.Sharing, snap.Tray)
        Assert.True(snap.Parts.ContainsKey("sharing"))
        Assert.True(snap.Parts.ContainsKey("scheduling"))
        Assert.True(snap.Parts.ContainsKey("exchange-account"))
        Assert.True(snap.Parts.ContainsKey("exchange-server"))
        Assert.True(snap.Parts.ContainsKey("live"))
        Assert.True(snap.Parts.ContainsKey("program"))
        Assert.Equal(OverviewMark.Working, snap.Part("sharing").Mark)
        Assert.Equal(Localization.TF("работает · папок: {0}", 3), snap.Part("sharing").Words)
        Assert.All(snap.Lines, Sub(l) Assert.Equal(FixedNow, l.TakenAt))
    End Sub

    <Fact>
    Public Sub NotChecked_lines_never_count_as_failed()
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = True,
            .WorkerAnswered = False,
            .ScheduledInstalled = True,
            .OperationsRead = False,
            .AccountOffered = True,
            .AccountConfigured = False,
            .ExchangeServerInstalled = True,
            .ExchangeServerKind = ExchangeRunKind.Unreadable}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)

        Assert.Equal(0, snap.FailedCount)
        Assert.Empty(snap.FailedChecks())
        Assert.False(snap.HasProblem)
        Assert.Contains(snap.Lines, Function(l) l.Verdict = DiagnosticVerdict.NotChecked)
    End Sub

    <Fact>
    Public Sub Tray_state_prefers_on_air_then_sharing_then_idle()
        Dim inputs As ManagerSnapshotInputs = AllWorkingInputs()
        inputs.SftpRunning = False
        inputs.LiveRunning = False
        Assert.Equal(TrayState.Idle, ManagerSnapshotBuilder.Build(inputs, FixedNow).Tray)

        inputs.SftpRunning = True
        inputs.LiveRunning = False
        Assert.Equal(TrayState.Sharing, ManagerSnapshotBuilder.Build(inputs, FixedNow).Tray)

        inputs.SftpRunning = True
        inputs.LiveRunning = True
        inputs.LiveSource = "Screen 1"
        Dim onAirSnap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)
        Assert.Equal(TrayState.OnAir, onAirSnap.Tray)
        Assert.True(onAirSnap.OnAir)
        Assert.Equal("Screen 1", onAirSnap.OnAirSource)
    End Sub

    <Fact>
    Public Sub BackgroundLine_has_no_autostart_tail()
        Dim inputs As ManagerSnapshotInputs = AllWorkingInputs()
        inputs.ServiceHost = False
        inputs.AutostartOn = False
        Dim userSnap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)
        Assert.Equal(Localization.T("Работает в фоне: менеджер в трее"), userSnap.BackgroundLine)
        Assert.DoesNotContain(Localization.T("запуск при входе: выкл."), userSnap.BackgroundLine)

        inputs.ServiceHost = True
        inputs.AutostartOn = True
        Dim svcSnap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)
        Assert.Equal(Localization.T("Работает в фоне: служба Windows и менеджер в трее"), svcSnap.BackgroundLine)
        Assert.DoesNotContain(Localization.T("запуск при входе: вкл."), svcSnap.BackgroundLine)
    End Sub

    <Fact>
    Public Sub Failed_checks_are_ordered_worst_first_and_keep_operation_index()
        Dim inputs As ManagerSnapshotInputs = AllWorkingInputs()
        inputs.AutostartOn = False
        inputs.ScheduledPaused = True
        inputs.PausedRead = True
        inputs.PortVerdict = PortVerdict.Blocked
        inputs.PortBlockedLine = "blocked"
        inputs.AccountState = ExchangeAgentState.SignInAgain
        inputs.ExchangeServerKind = ExchangeRunKind.ServiceStopped
        inputs.FileDoPresent = False
        inputs.Operations.Clear()
        inputs.Operations.Add(New DiagnosticOperationReading With {.Name = "FirstOk", .LastRunFailed = False})
        inputs.Operations.Add(New DiagnosticOperationReading With {.Name = "SecondBad", .LastRunFailed = True, .Reason = "disk full", .NeedsFileDo = True})
        inputs.Operations.Add(New DiagnosticOperationReading With {.Name = "ThirdBad", .LastRunFailed = True, .Reason = "denied"})
        Dim probeTime As New DateTime(2026, 11, 26, 13, 55, 0)
        inputs.InternetLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.Fails, "closed")
        inputs.InternetLine.TakenAt = probeTime

        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)

        Dim tokens As String() = snap.FailedChecks().Select(Function(l) DiagnosticsModel.CheckToken(l.Check)).ToArray()
        Assert.Equal(New String() {
            "firewall",
            "internet",
            "account",
            "local-exchange-server",
            "schedule-paused",
            "operation-last-run",
            "operation-last-run",
            "filedo",
            "autostart"}, tokens)

        Dim opFailures As DiagnosticLine() = snap.FailedChecks().Where(Function(l) l.Check = DiagnosticCheck.OperationLastRun).ToArray()
        Assert.Equal(2, opFailures(0).OperationIndex)
        Assert.Equal(3, opFailures(1).OperationIndex)

        Assert.Equal(probeTime, snap.Lines.Single(Function(l) l.Check = DiagnosticCheck.Internet).TakenAt)
        Assert.True(snap.Fails("firewall"))
        Assert.True(snap.Fails("internet"))
        Assert.False(snap.Fails("worker"))
        Assert.True(snap.HasProblem)
    End Sub

    <Fact>
    Public Sub Uninstalled_parts_are_omitted_from_parts_dictionary()
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = False,
            .ScheduledInstalled = False,
            .AccountOffered = False,
            .ExchangeServerInstalled = False,
            .LiveOffered = False,
            .AutostartOn = True}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)

        Assert.Single(snap.Parts)
        Assert.True(snap.Parts.ContainsKey("program"))
        Assert.Same(SnapshotPart.Empty, snap.Part("sharing"))
    End Sub

    <Theory>
    <InlineData("clean", False, False, False, False, "", "", "Off", "выключено", False)>
    <InlineData("linked", True, True, False, False, "", "", "Off", "не нужен", False)>
    <InlineData("linked-local-on", True, True, True, True, "", "", "Working", "работает · папок: 1", False)>
    <InlineData("local-stopped", True, True, True, False, "", "", "Problem", "остановлено", True)>
    <InlineData("local-port-failed", True, True, False, False, "port busy", "", "Problem", "остановлено", True)>
    <InlineData("local-refused", True, True, False, False, "", "incompatible worker", "Problem", "не запущено", True)>
    Public Sub Sharing_part_state_texts_cover_clean_linked_local_on_and_failed(
            scenario As String, featuresOn As Boolean, personalActive As Boolean, strictOn As Boolean,
            sftpRunning As Boolean, portWarning As String, refusal As String,
            expectedMark As String, expectedWords As String, expectedProblem As Boolean)
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = featuresOn,
            .PersonalCircleActive = personalActive,
            .StrictServerFeaturesOn = strictOn,
            .WorkerAnswered = (refusal.Length = 0),
            .SftpRunning = sftpRunning,
            .Port = If(sftpRunning, 2222, 0),
            .FolderCount = 1,
            .PortWarning = portWarning,
            .Refusal = refusal,
            .PortVerdict = If(sftpRunning, PortVerdict.Open, PortVerdict.NotChecked),
            .AccountOffered = True,
            .AccountConfigured = personalActive,
            .AccountState = If(personalActive, ExchangeAgentState.Online, ExchangeAgentState.NotConfigured),
            .AutostartOn = True}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)
        Dim sharing As SnapshotPart = snap.Part("sharing")
        Assert.True(String.Equals(expectedMark, sharing.Mark.ToString(), StringComparison.Ordinal), $"{scenario}: mark {sharing.Mark}")
        Assert.True(String.Equals(expectedWords, sharing.Words, StringComparison.Ordinal), $"{scenario}: words '{sharing.Words}'")
        Assert.True(expectedProblem = snap.HasProblem, $"{scenario}: hasProblem {snap.HasProblem}")
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub Overview_offers_add_device_in_every_account_state(configured As Boolean)
        Dim inputs As ManagerSnapshotInputs = AllWorkingInputs()
        inputs.AccountOffered = True
        inputs.AccountConfigured = configured
        Dim ctx As New ManagerPageContext With {
            .ReadExchangeGate = Function() True,
            .Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshotBuilder.Build(inputs, FixedNow))}

        Dim myDevicesGroup = OverviewPage.Build(ctx).Groups.Single(Function(g) g.Id = ExternalControlElementIds.MyDevices)
        Assert.Contains(myDevicesGroup.Commands, Function(c) c.Id = "my-devices-add")
    End Sub

    <Fact>
    Public Async Function ForTests_service_returns_fixed_snapshot_and_never_reads_machine() As Task
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(AllWorkingInputs(), FixedNow)
        Dim svc As ManagerSnapshotService = ManagerSnapshotService.ForTests(snap)

        Assert.Same(snap, svc.Current)
        Assert.False(svc.FullRunActive)
        Assert.False(svc.IsChecking("sharing"))
        Assert.False(svc.IsChecking("internet"))
        Await svc.RefreshLocalAsync(CancellationToken.None)
        Await svc.RefreshAllAsync(CancellationToken.None)
        Assert.Same(snap, svc.Current)
    End Function

    <Fact>
    Public Sub ShouldRefreshSnapshotOnWorkerStatus_triggers_when_running_changes_even_if_already_reachable()
        Dim inputs As ManagerSnapshotInputs = AllWorkingInputs()
        inputs.WorkerAnswered = True
        inputs.SftpRunning = False
        inputs.BroadcastsOffered = False
        inputs.Counters = New SharingCounters With {.Reachable = True, .Running = False}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)

        Dim prev As New WorkerStatus With {.Running = False}
        Dim nextRunning As New WorkerStatus With {.Running = True}
        Dim nextSame As New WorkerStatus With {.Running = False}

        Assert.True(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(snap, prev, nextRunning))
        Assert.False(ManagerSnapshotService.ShouldRefreshSnapshotOnWorkerStatus(snap, prev, nextSame))
    End Sub

    <Fact>
    Public Sub Explicit_firewall_block_rule_surfaces_repair_on_Overview_even_when_worker_not_running()
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = True,
            .StrictServerFeaturesOn = False,
            .PersonalCircleActive = True,
            .WorkerAnswered = True,
            .SftpRunning = False,
            .FirewallBlockRuleFound = True,
            .AccountOffered = True,
            .AccountConfigured = True,
            .AccountState = ExchangeAgentState.Online,
            .AutostartOn = True}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)

        Assert.True(snap.Fails("firewall"))
        Assert.True(snap.HasProblem)
        Assert.Equal(ShellAction.RepairPort, snap.Part("sharing").Action)
        Dim card As OverviewCard = OverviewState.BuildSftpCard(inputs.ToOverviewInputs(FixedNow))
        Assert.NotNull(card.Warning)
        Assert.Equal(OverviewAction.PortRepair, card.Warning.Action)
        Assert.Equal(OverviewMark.Problem, card.Mark)
    End Sub

    <Fact>
    Public Sub Overview_hides_non_counting_group_row_counts_and_deduplicates_enable_server_button()
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = False,
            .AutostartOn = True,
            .FirstStepsDismissed = False}
        Dim snap As ManagerSnapshot = ManagerSnapshotBuilder.Build(inputs, FixedNow)
        Assert.False(snap.HasProblem)
        Dim ctx As New ManagerPageContext With {
            .Parts = New StaticInstalledParts("sharing"),
            .Snapshot = ManagerSnapshotService.ForTests(snap)}
        Dim page As Sza.UiKit.Model.SettingsPage = OverviewPage.Build(ctx)

        Assert.False(page.Groups.Single(Function(g) g.Id = "state").ShowRowCount)
        Assert.False(page.Groups.Single(Function(g) g.Id = "first-steps").ShowRowCount)
        Assert.False(page.Groups.Single(Function(g) g.Id = "checks").ShowRowCount)
        Assert.False(page.Groups.Single(Function(g) g.Id = "counters").ShowRowCount)
        Assert.True(page.Groups.Single(Function(g) g.Id = "attention").ShowRowCount)

        Dim stateSharing = DirectCast(page.Groups.Single(Function(g) g.Id = "state").DynamicRows.Invoke().Single(Function(r) r.Id = "state.sharing"), Sza.UiKit.Model.StateSetting)
        Assert.Null(stateSharing.Command)
        Assert.Empty(page.Groups.Single(Function(g) g.Id = "attention").DynamicRows.Invoke())

        inputs.FirstStepsDismissed = True
        Dim dismissedCtx As New ManagerPageContext With {
            .Parts = New StaticInstalledParts("sharing"),
            .Snapshot = ManagerSnapshotService.ForTests(ManagerSnapshotBuilder.Build(inputs, FixedNow))}
        Dim dismissedPage As Sza.UiKit.Model.SettingsPage = OverviewPage.Build(dismissedCtx)
        Dim dismissedStateSharing = DirectCast(dismissedPage.Groups.Single(Function(g) g.Id = "state").DynamicRows.Invoke().Single(Function(r) r.Id = "state.sharing"), Sza.UiKit.Model.StateSetting)
        Assert.NotNull(dismissedStateSharing.Command)
        Assert.Equal("state-sharing-act", dismissedStateSharing.Command.Id)
    End Sub

    Private NotInheritable Class StaticInstalledParts
        Implements Sza.UiKit.Host.IInstalledParts
        Private ReadOnly _ids As HashSet(Of String)
        Friend Sub New(ParamArray ids As String())
            _ids = New HashSet(Of String)(ids, StringComparer.Ordinal)
        End Sub
        Public ReadOnly Property SetId As String Implements Sza.UiKit.Host.IInstalledParts.SetId
            Get
                Return "test"
            End Get
        End Property
        Public Function Has(partId As String) As Boolean Implements Sza.UiKit.Host.IInstalledParts.Has
            Return _ids.Contains(partId)
        End Function
    End Class

End Class
