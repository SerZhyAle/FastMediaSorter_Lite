Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Host
Imports Fms.UiKit.Probe

Friend NotInheritable Class ManagerFixture

    Private Shared ReadOnly StateList As String() = {
        "default", "empty", "failed", "off", "broken",
        "all-failing", "not-checked", "no-worker",
        "fresh", "half", "complete", "dismissed", "gate-off"
    }
    Private Shared ReadOnly FixedNow As New DateTime(2026, 11, 25, 14, 2, 0, DateTimeKind.Local)

    Private Sub New()
    End Sub

    Friend Shared ReadOnly Property States As IReadOnlyList(Of String)
        Get
            Return StateList
        End Get
    End Property

    Friend Shared Function Context(state As String, Optional setId As String = Nothing) As ManagerPageContext
        Dim normalized As String = If(state, "default").ToLowerInvariant()
        If Array.IndexOf(StateList, normalized) < 0 Then
            Throw New ArgumentException("Unknown manager fixture state: " & state, NameOf(state))
        End If

        Dim effectiveSet As String = If(String.IsNullOrEmpty(setId), "sharing-exchange", setId)
        Dim parts As IInstalledParts = SceneSets.Parts(effectiveSet)

        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-tests", "ui-fixture", Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)

        Dim engine As New ScheduledEngine(
            New ScheduledStore(folder),
            New ScheduledJournal(folder),
            New ScheduledServices With {
                .Clock = Function() New DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Unspecified)
            })

        Dim featureOn As Boolean = Not String.Equals(normalized, "off", StringComparison.Ordinal) AndAlso
                                   Not String.Equals(normalized, "broken", StringComparison.Ordinal)
        Dim autostartOn As Boolean = Not String.Equals(effectiveSet, "store", StringComparison.Ordinal) AndAlso
                                     Not String.Equals(normalized, "fresh", StringComparison.Ordinal) AndAlso
                                     Not String.Equals(normalized, "all-failing", StringComparison.Ordinal)

        If String.Equals(normalized, "default", StringComparison.Ordinal) OrElse
           String.Equals(normalized, "complete", StringComparison.Ordinal) OrElse
           String.Equals(normalized, "dismissed", StringComparison.Ordinal) Then
            Dim actions As ScheduledAction() = {
                ScheduledAction.Copy,
                ScheduledAction.Move,
                ScheduledAction.Backup
            }
            For i As Integer = 0 To 2
                Dim suffix As String = ChrW(AscW("A"c) + i).ToString()
                engine.Upsert(New ScheduledOperation With {
                    .Id = "fixture-op-" & (i + 1).ToString(CultureInfo.InvariantCulture),
                    .Name = "Operation " & suffix,
                    .Enabled = True,
                    .Action = actions(i),
                    .Source = New ScheduledLocation With {.Path = "C:\Fixture\" & suffix},
                    .Destination = New ScheduledLocation With {.Path = "C:\Fixture\Out" & suffix}
                })
            Next
        End If

        Dim snapshot As ManagerSnapshot = BuildSnapshot(normalized, parts, effectiveSet)

        Return New ManagerPageContext With {
            .Engine = engine,
            .AutostartEnabled = Function() autostartOn,
            .FeatureEnabled = Function() featureOn,
            .SetFeatureEnabled = Sub(v) featureOn = v,
            .Parts = parts,
            .Snapshot = ManagerSnapshotService.ForTests(snapshot)
        }
    End Function

    Friend Shared Function BuildSnapshot(normalized As String, parts As IInstalledParts, setId As String) As ManagerSnapshot
        Dim hasSharing As Boolean = parts.Has("sharing")
        Dim hasScheduling As Boolean = parts.Has("scheduling")
        Dim hasAccount As Boolean = parts.Has("exchange-account")
        Dim hasServer As Boolean = parts.Has("exchange-server")
        Dim isStore As Boolean = String.Equals(setId, "store", StringComparison.Ordinal)
        Dim isService As Boolean = parts.Has("service")

        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = hasSharing,
            .WorkerAvailable = hasSharing,
            .ServerFeaturesOn = hasSharing AndAlso normalized <> "gate-off" AndAlso normalized <> "fresh" AndAlso normalized <> "off",
            .ServiceHost = isService,
            .WorkerAnswered = hasSharing AndAlso normalized <> "no-worker" AndAlso normalized <> "not-checked" AndAlso normalized <> "gate-off" AndAlso normalized <> "fresh",
            .WorkerAnsweredOnce = hasSharing AndAlso normalized <> "no-worker" AndAlso normalized <> "not-checked" AndAlso normalized <> "gate-off" AndAlso normalized <> "fresh",
            .SftpRunning = hasSharing AndAlso normalized <> "no-worker" AndAlso normalized <> "not-checked" AndAlso normalized <> "gate-off" AndAlso normalized <> "fresh" AndAlso normalized <> "off",
            .Port = 2222,
            .FolderCount = If(normalized = "fresh" OrElse normalized = "empty", 0, 2),
            .PortVerdict = If(normalized = "all-failing" OrElse normalized = "broken" OrElse normalized = "failed", PortVerdict.Blocked, If(normalized = "not-checked", PortVerdict.NotChecked, PortVerdict.Open)),
            .PortBlockedLine = If(normalized = "all-failing" OrElse normalized = "broken" OrElse normalized = "failed", "Port 2222 blocked", ""),
            .AccountOffered = hasAccount,
            .AccountConfigured = hasAccount AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty",
            .AccountState = If(normalized = "all-failing" OrElse normalized = "broken", ExchangeAgentState.SignInAgain, If(hasAccount AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty", ExchangeAgentState.Online, ExchangeAgentState.NotConfigured)),
            .LiveOffered = hasSharing,
            .LiveRunning = False,
            .BroadcastsOffered = hasSharing,
            .ScheduledInstalled = hasScheduling,
            .OperationsRead = hasScheduling AndAlso normalized <> "not-checked",
            .PausedRead = If(hasScheduling AndAlso normalized <> "not-checked", normalized = "all-failing", CType(Nothing, Boolean?)),
            .ScheduledPaused = normalized = "all-failing",
            .ScheduledCount = If(hasScheduling AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty" AndAlso normalized <> "not-checked", 3, 0),
            .ScheduledArmed = If(hasScheduling AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty" AndAlso normalized <> "not-checked", 3, 0),
            .EnabledOperations = If(hasScheduling AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty" AndAlso normalized <> "not-checked", 3, 0),
            .NextRun = If(hasScheduling AndAlso normalized <> "fresh" AndAlso normalized <> "half" AndAlso normalized <> "empty" AndAlso normalized <> "not-checked", FixedNow.AddHours(2), CType(Nothing, DateTime?)),
            .FileDoPresent = If(normalized = "all-failing", False, If(normalized = "not-checked", CType(Nothing, Boolean?), True)),
            .ExchangeServerInstalled = hasServer,
            .ExchangeServerKind = If(Not hasServer, ExchangeRunKind.Unreadable, If(normalized = "all-failing" OrElse normalized = "broken", ExchangeRunKind.Stopped, If(normalized = "not-checked", ExchangeRunKind.Unreadable, ExchangeRunKind.ServiceRunning))),
            .LocalServerHasAccount = If(Not hasServer, CType(Nothing, Boolean?), If(normalized = "complete", True, False)),
            .AutostartPackaged = isStore,
            .AutostartOn = If(normalized = "not-checked", CType(Nothing, Boolean?), Not (normalized = "fresh" OrElse normalized = "all-failing" OrElse normalized = "half")),
            .AppVersion = "26.11.25.1200",
            .FirstStepsDismissed = (normalized = "dismissed"),
            .PhoneSeenStored = (normalized = "complete" OrElse normalized = "default" OrElse normalized = "dismissed")
        }

        If inputs.OperationsRead AndAlso inputs.ScheduledCount > 0 Then
            inputs.Operations.Add(New DiagnosticOperationReading With {
                .Name = "Backup",
                .LastRunFailed = (normalized = "all-failing" OrElse normalized = "failed" OrElse normalized = "broken"),
                .Reason = If(normalized = "all-failing" OrElse normalized = "failed" OrElse normalized = "broken", "Target folder unavailable", ""),
                .NeedsFileDo = True})
        End If

        inputs.Counters = New SharingCounters With {
            .Reachable = inputs.WorkerAnswered,
            .Running = inputs.SftpRunning,
            .Port = inputs.Port,
            .HasStats = inputs.WorkerAnswered,
            .TotalConnections = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", 0, 14),
            .ConnectionsSinceStart = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", 0, 3),
            .FilesServedTotal = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", 0, 128),
            .FilesServedSinceStart = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", 0, 19),
            .LastConnectionAt = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", "", "2026-11-25T13:45:00Z"),
            .LastConnectionAddress = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", "", "192.168.1.42"),
            .FirstConnectionAt = If(normalized = "fresh" OrElse normalized = "half" OrElse normalized = "empty", "", "2026-11-01T09:10:00Z")
        }

        Dim fullRunAt As DateTime? = If(normalized = "not-checked", CType(Nothing, DateTime?), FixedNow)
        If normalized = "all-failing" Then
            inputs.InternetLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.Fails, "Connection refused")
            inputs.InternetLine.TakenAt = FixedNow
        ElseIf fullRunAt.HasValue AndAlso hasSharing AndAlso inputs.SftpRunning Then
            inputs.InternetLine = DiagnosticsModel.InternetLine(DiagnosticVerdict.Works, "")
            inputs.InternetLine.TakenAt = FixedNow
        End If

        If normalized = "half" Then
            inputs.ServerFeaturesOn = True
            inputs.FolderCount = 1
            inputs.PhoneSeenStored = False
            inputs.Counters.TotalConnections = 0
        End If

        Return ManagerSnapshotBuilder.Build(inputs, FixedNow, fullRunAt)
    End Function

End Class
