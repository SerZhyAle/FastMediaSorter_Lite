Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Host
Imports Sza.UiKit.Probe

Friend NotInheritable Class ManagerFixture

    Private Shared ReadOnly StateList As String() = {
        "default", "empty", "failed", "off", "broken",
        "selected", "loading", "expanded",
        "all-failing", "not-checked", "no-worker",
        "fresh", "half", "complete", "dismissed", "gate-off",
        "add", "edit", "invalid",
        "service", "user", "open", "open-encrypted", "key", "absent",
        "pending", "probing", "s1", "s2", "s3", "s4",
        "declined", "installer", "port", "no-port", "running", "done",
        "within-limit", "over-limit", "partial",
        "build-failed", "reveal-failed", "no-mail-handler", "mailto-failed",
        "several", "sharing", "sharing-and-busy", "access", "unavailable",
        "file", "folder", "external", "result"
    }
    Private Shared ReadOnly FixedNow As New DateTime(2026, 11, 25, 14, 2, 0, DateTimeKind.Local)

    Private Sub New()
    End Sub

    ''' <summary>The shared states and the page/dialog states of the account and scheduled fixtures.</summary>
    Friend Shared ReadOnly Property States As IReadOnlyList(Of String)
        Get
            Return StateList.Concat(ManagerAccount.States).Concat(ManagerScheduled.States).Distinct(StringComparer.Ordinal).ToArray()
        End Get
    End Property

    Friend Shared Function Context(state As String, Optional setId As String = Nothing) As ManagerPageContext
        Dim normalized As String = If(state, "default").ToLowerInvariant()
        If Not States.Contains(normalized) Then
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

        Dim snapshot As ManagerSnapshot = BuildSnapshot(normalized, parts, effectiveSet)

        Dim serverFeaturesOn As Boolean = Not (String.Equals(normalized, "off", StringComparison.Ordinal) OrElse
                                               String.Equals(normalized, "gate-off", StringComparison.Ordinal) OrElse
                                               String.Equals(normalized, "fresh", StringComparison.Ordinal))
        Dim workerAvailable As Boolean = parts.Has("sharing") AndAlso
                                         Not String.Equals(normalized, "broken", StringComparison.Ordinal)

        Dim foldersSource As FolderPageSource = ManagerFolders.Source(normalized)
        Dim phoneCode As PhoneCodeBuilder = BuildPhoneCode(normalized)
        Dim phoneCheck As New PhoneCodeAccessCheck(Function() True, Nothing) With {.FinishedOverride = True}
        Dim intake As New PhoneIntakeFlow(Function() "") With {.CameraAvailable = True}
        Dim internet As InternetAccessModel = BuildInternetModel(normalized, foldersSource.Status)
        Dim probe As New InternetProbe(Function(h, p) Task.FromResult(SftpProbe.ProbeResult.SshOk), Function() FixedNow)
        Dim firewall As New FirewallRepair(Function() String.Equals(normalized, "service", StringComparison.Ordinal) OrElse parts.Has("service"),
                                           Nothing, Nothing, Nothing)
        Dim disks As DiskListSource = BuildDisksSource(normalized)
        Dim diskCmds As New DiskCommands(disks, Function() Task.CompletedTask)
        Dim offeredManager As New PersonalOfferedManager(
            New PersonalOfferedStore(New OfferedMemorySettingsPort()),
            Function() If(String.Equals(normalized, "empty", StringComparison.Ordinal),
                          Array.Empty(Of PersonalOfferedDrive)(),
                          New PersonalOfferedDrive() {
                              New PersonalOfferedDrive("C:\", "System", DriveType.Fixed),
                              New PersonalOfferedDrive("E:\", "Archive", DriveType.Fixed)}),
            Function() Array.Empty(Of String)(),
            Function(p) New ShareRootParams(),
            Function(p, v) True,
            Function(f, b) Task.CompletedTask,
            Function() False)

        Dim ctx As New ManagerPageContext With {
            .ReadServerFeatures = Function() serverFeaturesOn,
            .ReadWorkerAvailable = Function() workerAvailable,
            .Folders = foldersSource,
            .OfferedFolders = offeredManager,
            .PhoneCode = phoneCode,
            .PhoneCheck = phoneCheck,
            .Intake = intake,
            .PhoneIntakeInitiallyOpen = String.Equals(normalized, "expanded", StringComparison.Ordinal),
            .Internet = internet,
            .Probe = probe,
            .Firewall = firewall,
            .Disks = disks,
            .DiskCommands = diskCmds,
            .MountedDrivesLoader = Function() If(String.Equals(normalized, "empty", StringComparison.Ordinal),
                                                 Array.Empty(Of MountedDrive)(),
                                                 New MountedDrive() {
                                                     New MountedDrive("E:\", Function() "Archive"),
                                                     New MountedDrive("F:\", Function() "Work")}),
            .FreeDriveLetters = Function() New String() {"X:", "Y:", "Z:"},
            .Engine = engine,
            .AutostartEnabled = Function() autostartOn,
            .FeatureEnabled = Function() featureOn,
            .SetFeatureEnabled = Sub(v) featureOn = v,
            .Parts = parts,
            .Snapshot = ManagerSnapshotService.ForTests(snapshot)
        }
        ManagerSettings.Apply(ctx, normalized, parts, effectiveSet)
        ManagerScheduled.Apply(ctx, normalized)
        ManagerAccount.Apply(ctx, normalized)
        ManagerBroadcasts.Apply(ctx, normalized)
        ManagerServer.Apply(ctx, normalized, parts)
        Return ctx
    End Function

    Private Shared Function BuildPhoneCode(normalized As String) As PhoneCodeBuilder
        Dim builder As New PhoneCodeBuilder() With {.ServerLanOnly = Function() False}
        If String.Equals(normalized, "default", StringComparison.Ordinal) OrElse
           String.Equals(normalized, "expanded", StringComparison.Ordinal) Then
            Dim qrPng As Byte() = ShareConfigBuilder.QrPngForText("fms-sample-not-a-working-code")
            builder.Last = New PhoneCode("{}", QrCodeImage.FromPng(qrPng), False, True, FixedNow)
        End If
        Return builder
    End Function

    Private Shared Function BuildInternetModel(normalized As String, status As WorkerStatus) As InternetAccessModel
        Dim verdict As PortVerdict = If(String.Equals(normalized, "broken", StringComparison.Ordinal),
                                        PortVerdict.Blocked, PortVerdict.Open)
        Dim model As New InternetAccessModel(
            Function() Task.FromResult(status),
            Function(port) verdict,
            Function() "192.168.1.1",
            Function() "192.168.1.20",
            Function() New RouterIdentity With {.Vendor = "Keenetic", .Model = "Giga"},
            Function(ms, ct) Task.CompletedTask)
        model.Apply(status)
        Return model
    End Function

    Private Shared Function BuildDisksSource(normalized As String) As DiskListSource
        If String.Equals(normalized, "failed", StringComparison.Ordinal) Then
            Return New DiskListSource(
                Function() Task.FromResult(New WorkerResponse With {.Ok = False, .Error = "fixture failure"}),
                Sub(d)
                End Sub)
        End If
        Dim rows As SharedDisk() = If(String.Equals(normalized, "empty", StringComparison.Ordinal),
                                      Array.Empty(Of SharedDisk)(),
                                      FixtureDisks())
        Dim source As New DiskListSource(
            Function() Task.FromResult(New WorkerResponse With {.Ok = True, .SchemaVersion = 2, .Disks = rows.ToList()}),
            Sub(d)
            End Sub)
        source.Seed(rows)
        source.IsBusy = String.Equals(normalized, "loading", StringComparison.Ordinal)
        Return source
    End Function

    Private Shared Function FixtureDisks() As SharedDisk()
        Return New SharedDisk() {
            New SharedDisk With {
                .ContainerId = "disk-1",
                .ContainerPath = "D:\Vaults\Family.fdd",
                .RootName = "Family",
                .State = "open",
                .Holder = "session",
                .ReadOnly = False,
                .Autostart = True,
                .Encrypted = True,
                .OpenHandles = 2,
                .MountPath = "X:\"},
            New SharedDisk With {
                .ContainerId = "disk-2",
                .ContainerPath = "D:\Vaults\Archive.fdd",
                .RootName = "Archive",
                .State = "closed",
                .Holder = "none",
                .ReadOnly = True,
                .Autostart = False,
                .Encrypted = False,
                .OpenHandles = 0,
                .MountPath = ""}}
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

    Private NotInheritable Class OfferedMemorySettingsPort
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim val As String = Nothing
            Return If(_values.TryGetValue(name, val), val, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(name) = If(value, "")
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(name)
        End Sub
    End Class

End Class
