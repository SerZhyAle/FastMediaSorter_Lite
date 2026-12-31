Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>FMSWIN-1507: tests for ::fms-circle-notify:: / ::fms-circle-switch:: parsing, non-destructive
''' notify handling when Share Manager already holds another account, non-destructive abort on handover failure,
''' and safe pairing-code switch without account-delete.</summary>
<Collection("Exchange device host")>
Public Class ViewerManagerAccountSyncSwitchTests

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing AndAlso Not File.Exists(Path.Combine(dir.FullName, "src", "Main_Form.ShareLauncher.vb"))
            dir = dir.Parent
        End While
        Assert.NotNull(dir)
        Return dir.FullName
    End Function

    Private Shared Function CreateTempViewerStore(entry As ExchangeEntry, createCircle As Boolean) As (Dir As String, Port As ExchangeDeviceAgentTests.MemoryPort, Store As ExchangeEntryStore)
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-1507-viewer-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Dim port As New ExchangeDeviceAgentTests.MemoryPort()
        Dim store As New ExchangeEntryStore(port, dir, New ExchangeDeviceAgentTests.XorCipher())
        Assert.True(store.Upsert(entry))
        If createCircle Then
            Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
            RandomNumberGenerator.Fill(secret)
            Dim state As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(ExchangeIds.NewId(), secret, 1UI, String.Empty, Nothing, state))
            Using state
                Assert.True(store.CircleStoreFor(entry.Id).Save(state))
            End Using
        End If
        Return (dir, port, store)
    End Function

    Private Shared Sub DeleteDirSafe(dir As String)
        Try
            If Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(dir) Then Directory.Delete(dir, True)
        Catch ex As IOException
        End Try
    End Sub

    <Fact>
    Public Sub CompanionCommand_Parse_and_LaunchArguments_handle_circle_notify_and_switch()
        Dim notifyCmd As CompanionCommand = CompanionCommand.Parse(CompanionCommand.CircleNotifyCommand)
        Assert.Equal(CompanionCommandKind.CircleNotify, notifyCmd.Kind)
        Assert.Equal("", notifyCmd.TargetPath)

        Dim switchCmd As CompanionCommand = CompanionCommand.Parse(CompanionCommand.CircleSwitchCommand)
        Assert.Equal(CompanionCommandKind.CircleSwitch, switchCmd.Kind)
        Assert.Equal("", switchCmd.TargetPath)

        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse("::FMS-CIRCLE-NOTIFY::").Kind)
        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse("::FMS-CIRCLE-SWITCH::").Kind)
        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse(CompanionCommand.CircleNotifyCommand & " x").Kind)
        Assert.Equal(CompanionCommandKind.Invalid, CompanionCommand.Parse(CompanionCommand.CircleSwitchCommand & " x").Kind)

        Dim traySwitchPlan As LaunchPlan = LaunchArguments.Classify(New String() {Program.TrayFlag, Program.CircleSwitchFlag})
        Assert.True(traySwitchPlan.SilentTray)
        Assert.True(traySwitchPlan.CircleSwitchRequested)
        Assert.False(traySwitchPlan.WindowRequested)
        Assert.Equal(CompanionCommand.CircleSwitchCommand, traySwitchPlan.ForwardPayload())
        Assert.Equal(LandingIntent.NoWindow, ShareLanding.ColdStartRequest(traySwitchPlan).Intent)

        Dim notifyPlan As LaunchPlan = LaunchArguments.Classify(New String() {CompanionCommand.CircleNotifyCommand})
        Assert.True(notifyPlan.CircleNotifyRequested)
        Assert.False(notifyPlan.WindowRequested)
        Assert.Equal(CompanionCommand.CircleNotifyCommand, notifyPlan.ForwardPayload())
        Assert.Equal(LandingIntent.NoWindow, ShareLanding.ColdStartRequest(notifyPlan).Intent)

        Dim launcher As String = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Main_Form.ShareLauncher.vb"))
        Dim mNotify As Match = Regex.Match(launcher, "CompanionCircleNotifyCommand As String = ""([^""]+)""")
        Dim mSwitch As Match = Regex.Match(launcher, "CompanionCircleSwitchCommand As String = ""([^""]+)""")
        Dim mFlag As Match = Regex.Match(launcher, "CompanionCircleSwitchFlag As String = ""([^""]+)""")
        Assert.True(mNotify.Success)
        Assert.True(mSwitch.Success)
        Assert.True(mFlag.Success)
        Assert.Equal(CompanionCommand.CircleNotifyCommand, mNotify.Groups(1).Value)
        Assert.Equal(CompanionCommand.CircleSwitchCommand, mSwitch.Groups(1).Value)
        Assert.Equal(Program.CircleSwitchFlag, mFlag.Groups(1).Value)
    End Sub

    <Fact>
    Public Async Function CircleNotify_never_replaces_or_mutates_store_when_manager_holds_another_account() As Task
        Dim oldDeviceId As String = ExchangeIds.NewId()
        Dim oldServer As String = "127.0.0.1:24441"
        Dim oldLogin As String = "old-user"
        Dim viewerPipe As String = "fms-1507-notify-viewer-" & Guid.NewGuid().ToString("N")
        Dim viewerDeviceId As String = ExchangeIds.NewId()
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleState As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeIds.NewId(), secret, 1UI, String.Empty, Nothing, circleState))

        Using rig As New ExchangeDeviceAgentTests.Rig(),
              viewerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              stateHolder As ExchangeCircleState = circleState
            Dim circleStore As New ExchangeMemoryCircleStore()
            Assert.True(circleStore.Save(stateHolder))
            Dim trustStore As New ExchangeMemorySealedTrustStore()
            Dim scopeBytes As Byte() = Nothing
            Assert.True(ExchangeCircleCrypto.TryBuildServerScope("203.0.113.5:22022", "127.0.0.1:24442", "viewer-user", scopeBytes))

            rig.Ports.Accounts.Save(New ExchangeAccount(oldServer, oldLogin, "", ExchangeCertificateKind.CaSigned, oldDeviceId, "OLD-PC"))
            rig.Ports.ViewerLocalHandoverPipeName = viewerPipe
            Dim writesBefore As Integer = rig.Port.Writes
            Dim changedRaised As Integer = 0

            Using viewerServer As New ExchangeCircleLocalHandoverServer(
                viewerDeviceId,
                Function() ExchangeDeviceKey.FromPrivateScalar(viewerKey.ExportPrivateScalar()),
                circleStore,
                trustStore,
                Function() scopeBytes,
                pipeName:=viewerPipe,
                prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo("127.0.0.1:24442", "", "viewer-user", ExchangeStubAccount.PairingCode)))
                viewerServer.Start()
                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    AddHandler agent.CircleStateChanged, Sub(s, e) Interlocked.Increment(changedRaised)
                    Dim joined As Boolean = Await agent.HandleCircleNotifyAsync(CancellationToken.None)
                    Assert.False(joined)
                    Assert.Equal(writesBefore, rig.Port.Writes)
                    Dim afterAcc As ExchangeAccount = rig.Ports.Accounts.Load()
                    Assert.NotNull(afterAcc)
                    Assert.Equal(oldServer, afterAcc.Server)
                    Assert.Equal(oldLogin, afterAcc.Login)
                    Assert.Equal(oldDeviceId, afterAcc.DeviceId)
                    Assert.True(Volatile.Read(changedRaised) >= 1)
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function TryAutoJoinFromViewerAsync_skips_when_local_join_declined() As Task
        Using rig As New ExchangeDeviceAgentTests.Rig()
            rig.Ports.Accounts.SetLocalJoinDeclined(True)
            rig.Ports.ViewerLocalHandoverPipeName = "fms-1507-declined-" & Guid.NewGuid().ToString("N")
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim joined As Boolean = Await agent.TryAutoJoinFromViewerAsync(CancellationToken.None)
                Assert.False(joined)
                Assert.False(rig.Ports.Accounts.IsConfigured())
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function SwitchToViewerAccountAsync_preserves_existing_account_when_handover_pipe_unavailable() As Task
        Using oldAcc As New ExchangeStubAccount(),
              rig As New ExchangeDeviceAgentTests.Rig()
            rig.Ports.ViewerLocalHandoverPipeName = "fms-1507-missing-" & Guid.NewGuid().ToString("N")
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                Dim enrolled As ExchangeEnrollResult = Await agent.EnrollAsync(rig.Request(oldAcc), CancellationToken.None)
                Assert.Equal(ExchangeEnrollOutcome.Enrolled, enrolled.Outcome)
                Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online))

                Dim beforeAcc As ExchangeAccount = rig.Ports.Accounts.Load()
                Assert.NotNull(beforeAcc)
                Dim tokenBefore As String = ""
                Assert.True(rig.Ports.Credentials.TryLoad(beforeAcc.DeviceId, tokenBefore))

                Dim switched As Boolean = Await agent.SwitchToViewerAccountAsync(CancellationToken.None)
                Assert.False(switched)

                Dim afterAcc As ExchangeAccount = rig.Ports.Accounts.Load()
                Assert.NotNull(afterAcc)
                Assert.Equal(beforeAcc.Server, afterAcc.Server)
                Assert.Equal(beforeAcc.Login, afterAcc.Login)
                Assert.Equal(beforeAcc.DeviceId, afterAcc.DeviceId)
                Assert.Equal(beforeAcc.Pin, afterAcc.Pin)
                Dim tokenAfter As String = ""
                Assert.True(rig.Ports.Credentials.TryLoad(afterAcc.DeviceId, tokenAfter))
                Assert.Equal(tokenBefore, tokenAfter)
                Assert.Equal(0, oldAcc.CountOf("account-delete"))
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function SwitchToViewerAccountAsync_forgets_locally_without_account_delete_enrolls_joins_circle_sets_personal_and_applies_offered_folders() As Task
        Dim viewerPipe As String = "fms-1507-switch-viewer-" & Guid.NewGuid().ToString("N")
        Dim managerPipe As String = "fms-1507-switch-mgr-" & Guid.NewGuid().ToString("N")
        Dim viewerDeviceId As String = ExchangeIds.NewId()
        Dim viewerEntryId As String = ExchangeEntryStore.NewEntryId()
        Dim viewerStoreDir As String = ""
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleState As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeIds.NewId(), secret, 1UI, String.Empty, Nothing, circleState))

        Try
            Using oldAcc As New ExchangeStubAccount(),
                  viewerAcc As New ExchangeStubAccount(),
                  rig As New ExchangeDeviceAgentTests.Rig(),
                  viewerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  stateHolder As ExchangeCircleState = circleState
                viewerAcc.Features = {"directory", "tunnel", "pairing", ExchangeWire.FeatureCircle, ExchangeSealedNames.FeatureSealed}
                Dim viewerEntry As New ExchangeEntry(viewerEntryId, viewerAcc.Address, ExchangeStubAccount.Login,
                                                     viewerAcc.Fingerprint, ExchangeCertificateKind.Pinned,
                                                     viewerDeviceId, "VIEWER-PC", "Viewer", False)
                Dim viewerStoreTuple = CreateTempViewerStore(viewerEntry, createCircle:=True)
                viewerStoreDir = viewerStoreTuple.Dir

                Dim modePort As New ExchangeDeviceAgentTests.MemoryPort()
                Dim modeStore As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, modePort)
                Dim offeredApplyCount As Integer = 0
                Dim publishEnableCount As Integer = 0
                Dim managerCircleStore As New ExchangeMemoryCircleStore()
                Dim viewerCircleStore As New ExchangeMemoryCircleStore()
                Assert.True(viewerCircleStore.Save(stateHolder))
                Dim viewerTrustStore As New ExchangeMemorySealedTrustStore()
                Dim scopeBytes As Byte() = Nothing
                Assert.True(ExchangeCircleCrypto.TryBuildServerScope("203.0.113.5:22022", viewerAcc.Address, ExchangeStubAccount.Login, scopeBytes))

                rig.Ports.AccessMode = modeStore
                rig.Ports.CircleStore = managerCircleStore
                rig.Ports.ViewerEntries = viewerStoreTuple.Store
                rig.Ports.ViewerLocalHandoverPipeName = viewerPipe
                rig.Ports.LocalHandoverPipeName = managerPipe
                rig.Ports.OnPersonalOfferedApply = Sub() Interlocked.Increment(offeredApplyCount)
                rig.Ports.OnEnableSharePublishing = Sub() Interlocked.Increment(publishEnableCount)

                Using viewerServer As New ExchangeCircleLocalHandoverServer(
                    viewerDeviceId,
                    Function() ExchangeDeviceKey.FromPrivateScalar(viewerKey.ExportPrivateScalar()),
                    viewerCircleStore,
                    viewerTrustStore,
                    Function() scopeBytes,
                    pipeName:=viewerPipe,
                    prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(viewerAcc.Address, viewerAcc.Fingerprint, ExchangeStubAccount.Login, ExchangeStubAccount.PairingCode)))
                    viewerServer.Start()

                    Using agent As ExchangeDeviceAgent = rig.NewAgent()
                        Dim oldEnrolled As ExchangeEnrollResult = Await agent.EnrollAsync(rig.Request(oldAcc), CancellationToken.None)
                        Assert.Equal(ExchangeEnrollOutcome.Enrolled, oldEnrolled.Outcome)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online))
                        Dim oldDeviceId As String = rig.Ports.Accounts.Load().DeviceId
                        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount, agent.DetectViewerAccountMismatch().Kind)

                        Dim switched As Boolean = Await agent.SwitchToViewerAccountAsync(CancellationToken.None)
                        Assert.True(switched)

                        Assert.Equal(0, oldAcc.CountOf("account-delete"))
                        Dim newAcc As ExchangeAccount = rig.Ports.Accounts.Load()
                        Assert.NotNull(newAcc)
                        Assert.Equal(viewerAcc.Address, newAcc.Server)
                        Assert.Equal(ExchangeStubAccount.Login, newAcc.Login)
                        Assert.NotEqual(oldDeviceId, newAcc.DeviceId)
                        Assert.All(viewerAcc.EnrollPasswordsSeen(), Sub(pw) Assert.Equal("", pw))
                        Assert.True(viewerAcc.CountOf(ExchangeEnvelopeTypes.CircleRecordPut) >= 1)
                        Assert.True(managerCircleStore.Exists())
                        Assert.Equal(RemoteControlAccessMode.Personal, modeStore.Mode)
                        Assert.True(Volatile.Read(offeredApplyCount) >= 1)
                        Assert.True(Volatile.Read(publishEnableCount) >= 1)
                        Assert.True(agent.IsLocalHandoverRunning)
                        Assert.Equal(ExchangeAccountMismatchKind.None, agent.DetectViewerAccountMismatch().Kind)
                    End Using
                End Using
            End Using
        Finally
            DeleteDirSafe(viewerStoreDir)
        End Try
    End Function

    <Fact>
    Public Async Function TryAutoJoinFromViewerAsync_enrolls_joins_circle_enables_publishing_and_applies_offered_folders() As Task
        Dim viewerPipe As String = "fms-1491-autojoin-viewer-" & Guid.NewGuid().ToString("N")
        Dim managerPipe As String = "fms-1491-autojoin-mgr-" & Guid.NewGuid().ToString("N")
        Dim viewerDeviceId As String = ExchangeIds.NewId()
        Dim viewerEntryId As String = ExchangeEntryStore.NewEntryId()
        Dim viewerStoreDir As String = ""
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        RandomNumberGenerator.Fill(secret)
        Dim circleState As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeIds.NewId(), secret, 1UI, String.Empty, Nothing, circleState))

        Try
            Using viewerAcc As New ExchangeStubAccount(),
                  rig As New ExchangeDeviceAgentTests.Rig(),
                  viewerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
                  stateHolder As ExchangeCircleState = circleState
                viewerAcc.Features = {"directory", "tunnel", "pairing", ExchangeWire.FeatureCircle, ExchangeSealedNames.FeatureSealed}
                Dim viewerEntry As New ExchangeEntry(viewerEntryId, viewerAcc.Address, ExchangeStubAccount.Login,
                                                     viewerAcc.Fingerprint, ExchangeCertificateKind.Pinned,
                                                     viewerDeviceId, "VIEWER-PC", "Viewer", False)
                Dim viewerStoreTuple = CreateTempViewerStore(viewerEntry, createCircle:=True)
                viewerStoreDir = viewerStoreTuple.Dir

                Dim modePort As New ExchangeDeviceAgentTests.MemoryPort()
                Dim modeStore As New ExchangeRegistryAccessModeStore(ExchangeCommandProgram.ShareManager, modePort)
                Dim offeredApplyCount As Integer = 0
                Dim publishEnableCount As Integer = 0
                Dim managerCircleStore As New ExchangeMemoryCircleStore()
                Dim viewerCircleStore As New ExchangeMemoryCircleStore()
                Assert.True(viewerCircleStore.Save(stateHolder))
                Dim viewerTrustStore As New ExchangeMemorySealedTrustStore()
                Dim scopeBytes As Byte() = Nothing
                Assert.True(ExchangeCircleCrypto.TryBuildServerScope("203.0.113.5:22022", viewerAcc.Address, ExchangeStubAccount.Login, scopeBytes))

                rig.Ports.AccessMode = modeStore
                rig.Ports.CircleStore = managerCircleStore
                rig.Ports.ViewerEntries = viewerStoreTuple.Store
                rig.Ports.ViewerLocalHandoverPipeName = viewerPipe
                rig.Ports.LocalHandoverPipeName = managerPipe
                rig.Ports.OnPersonalOfferedApply = Sub() Interlocked.Increment(offeredApplyCount)
                rig.Ports.OnEnableSharePublishing = Sub() Interlocked.Increment(publishEnableCount)

                Using viewerServer As New ExchangeCircleLocalHandoverServer(
                    viewerDeviceId,
                    Function() ExchangeDeviceKey.FromPrivateScalar(viewerKey.ExportPrivateScalar()),
                    viewerCircleStore,
                    viewerTrustStore,
                    Function() scopeBytes,
                    pipeName:=viewerPipe,
                    prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(viewerAcc.Address, viewerAcc.Fingerprint, ExchangeStubAccount.Login, ExchangeStubAccount.PairingCode)))
                    viewerServer.Start()

                    Using agent As ExchangeDeviceAgent = rig.NewAgent()
                        Assert.False(rig.Ports.Accounts.IsConfigured())
                        Dim joined As Boolean = Await agent.HandleCircleNotifyAsync(CancellationToken.None)
                        Assert.True(joined)

                        Dim newAcc As ExchangeAccount = rig.Ports.Accounts.Load()
                        Assert.NotNull(newAcc)
                        Assert.Equal(viewerAcc.Address, newAcc.Server)
                        Assert.Equal(ExchangeStubAccount.Login, newAcc.Login)
                        Assert.True(managerCircleStore.Exists())
                        Assert.Equal(RemoteControlAccessMode.Personal, modeStore.Mode)
                        Assert.True(Volatile.Read(publishEnableCount) >= 1)
                        Assert.True(Volatile.Read(offeredApplyCount) >= 1)
                        Assert.True(agent.IsLocalHandoverRunning)
                        Assert.Equal(ExchangeAccountMismatchKind.None, agent.DetectViewerAccountMismatch().Kind)
                    End Using
                End Using
            End Using
        Finally
            DeleteDirSafe(viewerStoreDir)
        End Try
    End Function

End Class
