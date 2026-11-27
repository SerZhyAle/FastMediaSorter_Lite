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
        Assert.Equal(Localization.TF("работает · папок: {0} · порт {1}", 3, 2222), snap.Part("sharing").Words)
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

End Class
