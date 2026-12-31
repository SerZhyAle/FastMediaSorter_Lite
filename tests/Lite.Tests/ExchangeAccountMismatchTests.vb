#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.Win32
Imports Xunit

''' <summary>FMSWIN-1506: unit tests for ExchangeAccountMismatch and viewer-hosted local handover pipe naming.</summary>
Public Class ExchangeAccountMismatchTests

    Private Const ServerA As String = "alpha.example.test:8443"
    Private Const ServerB As String = "beta.example.test:8443"
    Private Const LoopbackServer As String = "127.0.0.1:8443"
    Private Const PinA As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"
    Private Const PinB As String = "SHA256:AbCdEfGhIjKlMnOpQrStUvWxYz0123456789+/ABCDE"

    Private Shared Function TempDir() As String
        Return Path.Combine(Path.GetTempPath(), "fms-mismatch-test-" & Guid.NewGuid().ToString("N"))
    End Function

    Private Shared Function MakeCircleState() As ExchangeCircleState
        Dim circleIdRaw(15) As Byte
        Dim circleSecret(31) As Byte
        RandomNumberGenerator.Fill(circleIdRaw)
        RandomNumberGenerator.Fill(circleSecret)
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeCircleCrypto.EncodeBase64Url(circleIdRaw), circleSecret, 1UI, "", Nothing, state))
        Return state
    End Function

    Private Shared Function MakeServerScope(endpoint As String, login As String) As Byte()
        Dim scope As Byte() = Nothing
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope(endpoint, "", login, scope))
        Return scope
    End Function

    Private Shared Function MakeEntry(server As String, login As String, Optional pin As String = "", Optional accountKind As String = "") As ExchangeEntry
        Dim certKind As ExchangeCertificateKind = If(pin.Length > 0, ExchangeCertificateKind.Pinned, ExchangeCertificateKind.CaSigned)
        Return New ExchangeEntry(ExchangeEntryStore.NewEntryId(), server, login, pin, certKind, ExchangeIds.NewId(), "ViewerPC", "", False, Nothing, "", accountKind)
    End Function

    Private Shared Function MakeAccount(server As String, login As String, Optional pin As String = "") As ExchangeAccount
        Dim certKind As ExchangeCertificateKind = If(pin.Length > 0, ExchangeCertificateKind.Pinned, ExchangeCertificateKind.CaSigned)
        Return New ExchangeAccount(server, login, pin, certKind, ExchangeIds.NewId(), "ManagerPC")
    End Function

    <Fact>
    Public Sub Two_stores_with_different_accounts_report_different_account()
        Dim managerSettings As New ExchangeStoresTests.MemorySettings()
        Dim viewerSettings As New ExchangeStoresTests.MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim accounts As New ExchangeAccountStore(managerSettings)
            Dim entries As New ExchangeEntryStore(viewerSettings, dir)

            accounts.Save(MakeAccount(ServerA, "alice", PinA))

            Dim viewerEntry As ExchangeEntry = entries.Propose(ServerB, "bob", "", "ViewerPC").WithPin(PinB, ExchangeCertificateKind.Pinned)
            Assert.True(entries.Upsert(viewerEntry))
            Using state As ExchangeCircleState = MakeCircleState()
                Assert.True(entries.CircleStoreFor(viewerEntry.Id).Save(state))
            End Using

            Dim report As ExchangeAccountMismatchReport = ExchangeAccountMismatch.Detect(accounts, entries)
            Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount, report.Kind)
            Assert.Equal(viewerEntry.Id, report.ViewerEntryId)
            Assert.Equal(ServerB, report.ViewerServer)
            Assert.Equal("bob", report.ViewerLogin)
            Assert.Equal(ServerA, report.ManagerServer)
            Assert.Equal("alice", report.ManagerLogin)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Matching_accounts_report_none_including_when_second_active_entry_matches()
        Dim managerSettings As New ExchangeStoresTests.MemorySettings()
        Dim viewerSettings As New ExchangeStoresTests.MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim accounts As New ExchangeAccountStore(managerSettings)
            Dim entries As New ExchangeEntryStore(viewerSettings, dir)

            accounts.Save(MakeAccount(ServerA, "Alice"))

            Dim otherEntry As ExchangeEntry = entries.Propose(ServerB, "other", "", "ViewerPC")
            Dim matchingEntry As ExchangeEntry = entries.Propose("ALPHA.EXAMPLE.TEST:8443", "alice", "", "ViewerPC")
            Assert.True(entries.Upsert(otherEntry))
            Assert.True(entries.Upsert(matchingEntry))
            Using state1 As ExchangeCircleState = MakeCircleState(), state2 As ExchangeCircleState = MakeCircleState()
                Assert.True(entries.CircleStoreFor(otherEntry.Id).Save(state1))
                Assert.True(entries.CircleStoreFor(matchingEntry.Id).Save(state2))
            End Using

            Dim report As ExchangeAccountMismatchReport = ExchangeAccountMismatch.Detect(accounts, entries)
            Assert.Equal(ExchangeAccountMismatchKind.None, report.Kind)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Loopback_and_public_host_match_when_login_and_valid_pin_match_only()
        Dim viewerPublic As ExchangeEntry = MakeEntry(ServerA, "Alice", PinA)
        Dim managerLoopbackSamePin As ExchangeAccount = MakeAccount(LoopbackServer, "alice", PinA)
        Dim managerLoopbackDiffPin As ExchangeAccount = MakeAccount(LoopbackServer, "alice", PinB)
        Dim managerLoopbackNoPin As ExchangeAccount = MakeAccount(LoopbackServer, "alice", "")
        Dim managerLoopbackDiffLogin As ExchangeAccount = MakeAccount(LoopbackServer, "bob", PinA)
        Dim active As Func(Of String, Boolean) = Function(id) True

        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(managerLoopbackSamePin, {viewerPublic}, active).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount,
                     ExchangeAccountMismatch.Detect(managerLoopbackDiffPin, {viewerPublic}, active).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount,
                     ExchangeAccountMismatch.Detect(managerLoopbackNoPin, {viewerPublic}, active).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount,
                     ExchangeAccountMismatch.Detect(managerLoopbackDiffLogin, {viewerPublic}, active).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount,
                     ExchangeAccountMismatch.Detect(managerLoopbackNoPin, {MakeEntry(ServerA, "Alice", "")}, active).Kind)
    End Sub

    <Fact>
    Public Sub Unconfigured_share_manager_reports_share_manager_not_configured_for_first_active_entry()
        Dim managerSettings As New ExchangeStoresTests.MemorySettings()
        Dim viewerSettings As New ExchangeStoresTests.MemorySettings()
        Dim dir As String = TempDir()
        Try
            Dim accounts As New ExchangeAccountStore(managerSettings)
            Dim entries As New ExchangeEntryStore(viewerSettings, dir)

            Dim inactive As ExchangeEntry = entries.Propose(ServerB, "inactive", "", "ViewerPC")
            Dim activeFirst As ExchangeEntry = entries.Propose(ServerA, "alice", "", "ViewerPC")
            Assert.True(entries.Upsert(inactive))
            Assert.True(entries.Upsert(activeFirst))
            Using state As ExchangeCircleState = MakeCircleState()
                Assert.True(entries.CircleStoreFor(activeFirst.Id).Save(state))
            End Using

            Dim report As ExchangeAccountMismatchReport = ExchangeAccountMismatch.Detect(accounts, entries)
            Assert.Equal(ExchangeAccountMismatchKind.ShareManagerNotConfigured, report.Kind)
            Assert.Equal(activeFirst.Id, report.ViewerEntryId)
            Assert.Equal(ServerA, report.ViewerServer)
            Assert.Equal("alice", report.ViewerLogin)
            Assert.Equal("", report.ManagerServer)
            Assert.Equal("", report.ManagerLogin)
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Viewer_without_active_circle_reports_none()
        Dim viewerEntry As ExchangeEntry = MakeEntry(ServerB, "bob", PinB)
        Dim managerAccount As ExchangeAccount = MakeAccount(ServerA, "alice", PinA)
        Dim noCircle As Func(Of String, Boolean) = Function(id) False

        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(managerAccount, {viewerEntry}, noCircle).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(Nothing, {viewerEntry}, noCircle).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(managerAccount, Array.Empty(Of ExchangeEntry)(), Function(id) True).Kind)
    End Sub

    <Fact>
    Public Sub Guest_viewer_entry_is_ignored_even_with_active_circle()
        Dim guest As ExchangeEntry = MakeEntry(ServerB, "guest-user", PinB, "guest")
        Dim regular As ExchangeEntry = MakeEntry(ServerA, "alice", PinA)
        Dim managerAccount As ExchangeAccount = MakeAccount("gamma.example.test:8443", "carol", PinB)
        Dim active As Func(Of String, Boolean) = Function(id) True

        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(managerAccount, {guest}, active).Kind)
        Assert.Equal(ExchangeAccountMismatchKind.None,
                     ExchangeAccountMismatch.Detect(Nothing, {guest}, active).Kind)

        Dim report As ExchangeAccountMismatchReport = ExchangeAccountMismatch.Detect(managerAccount, {guest, regular}, active)
        Assert.Equal(ExchangeAccountMismatchKind.DifferentAccount, report.Kind)
        Assert.Equal(regular.Id, report.ViewerEntryId)
        Assert.Equal(ServerA, report.ViewerServer)
        Assert.Equal("alice", report.ViewerLogin)
    End Sub

    <Fact>
    Public Sub Dormant_detect_creates_no_registry_key_no_folder_and_performs_zero_writes()
        Dim testKeyPath As String = "Software\SZA\FastMediaSorter_Test_Mismatch_" & Guid.NewGuid().ToString("N")
        Dim dir As String = TempDir()
        Try
            Dim regAccounts As New ExchangeAccountStore(New ExchangeRegistrySettings(testKeyPath))
            Dim regEntries As New ExchangeEntryStore(New ExchangeRegistrySettings(testKeyPath), dir)
            Assert.Equal(ExchangeAccountMismatchKind.None, ExchangeAccountMismatch.Detect(regAccounts, regEntries).Kind)
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(testKeyPath, False)
                Assert.Null(key)
            End Using
            Assert.False(Directory.Exists(dir))

            Dim memAccounts As New ExchangeStoresTests.MemorySettings()
            Dim memEntries As New ExchangeStoresTests.MemorySettings()
            Assert.Equal(ExchangeAccountMismatchKind.None,
                         ExchangeAccountMismatch.Detect(New ExchangeAccountStore(memAccounts), New ExchangeEntryStore(memEntries, dir)).Kind)
            Assert.Equal(0, memAccounts.Writes)
            Assert.Equal(0, memEntries.Writes)
            Assert.False(Directory.Exists(dir))
        Finally
            Using existing As RegistryKey = Registry.CurrentUser.OpenSubKey(testKeyPath, False)
                If existing IsNot Nothing Then Registry.CurrentUser.DeleteSubKeyTree(testKeyPath, False)
            End Using
            If Directory.Exists(dir) Then Directory.Delete(dir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Report_ToString_never_leaks_server_login_entry_id_or_fingerprint()
        Dim entryId As String = ExchangeEntryStore.NewEntryId()
        Dim cases As ExchangeAccountMismatchKind() = {
            ExchangeAccountMismatchKind.None,
            ExchangeAccountMismatchKind.ShareManagerNotConfigured,
            ExchangeAccountMismatchKind.DifferentAccount
        }
        For Each kind As ExchangeAccountMismatchKind In cases
            Dim report As New ExchangeAccountMismatchReport(kind, entryId, ServerA, "alice", ServerB, "bob")
            Dim text As String = report.ToString()
            Assert.Equal("ExchangeAccountMismatchReport(" & kind.ToString() & ")", text)
            Assert.DoesNotContain(entryId, text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain(ServerA, text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain(ServerB, text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("alice", text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("bob", text, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("SHA256:", text, StringComparison.OrdinalIgnoreCase)
        Next
    End Sub

    <Fact>
    Public Async Function Viewer_handover_pipe_runs_simultaneously_beside_manager_pipe_without_collision() As Task
        Assert.Equal("fms-circle-viewer-handover-", ExchangeCircleLocalPipe.ViewerNamePrefix)
        Dim hostViewerPipe As String = ExchangeCircleLocalPipe.ViewerPipeName()
        Dim hostManagerPipe As String = ExchangeCircleLocalPipe.PipeName()
        Assert.Equal(ExchangeCircleLocalPipe.ViewerNameForSid(ExchangeCircleLocalPipe.CurrentUserSid()), hostViewerPipe)
        Assert.StartsWith(ExchangeCircleLocalPipe.ViewerNamePrefix, hostViewerPipe, StringComparison.Ordinal)
        Assert.NotEqual(hostManagerPipe, hostViewerPipe)

        Dim testSid As String = "S-1-5-21-mismatch-test-" & Guid.NewGuid().ToString("N")
        Dim managerPipe As String = ExchangeCircleLocalPipe.NameForSid(testSid)
        Dim viewerPipe As String = ExchangeCircleLocalPipe.ViewerNameForSid(testSid)
        Assert.NotEqual(managerPipe, viewerPipe)

        Await AssertDualPipeRoundTripAsync(managerPipe, viewerPipe)
        Await TryLiveHostPipePairAsync(hostManagerPipe, hostViewerPipe)
    End Function

    Private Shared Async Function AssertDualPipeRoundTripAsync(managerPipe As String, viewerPipe As String) As Task
        Dim scopeA As Byte() = MakeServerScope(ServerA, "alice")
        Dim scopeB As Byte() = MakeServerScope(ServerB, "bob")
        Dim scopeBText As String = Encoding.UTF8.GetString(scopeB)

        Dim mgrStore As New ExchangeMemoryCircleStore()
        Dim vwrStore As New ExchangeMemoryCircleStore()
        Dim targetStore As New ExchangeMemoryCircleStore()
        Assert.True(mgrStore.Save(MakeCircleState()))
        Dim vwrState As ExchangeCircleState = MakeCircleState()
        Assert.True(vwrStore.Save(vwrState))

        Dim mgrDevId As String = ExchangeIds.NewId()
        Dim vwrDevId As String = ExchangeIds.NewId()
        Dim joinerDevId As String = ExchangeIds.NewId()
        Dim mgrTrust As New ExchangeMemorySealedTrustStore()
        Dim vwrTrust As New ExchangeMemorySealedTrustStore()
        Dim joinerTrust As New ExchangeMemorySealedTrustStore()

        Using mgrKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              vwrKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              joinerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              mgrServer As New ExchangeCircleLocalHandoverServer(
                  mgrDevId,
                  Function() ExchangeDeviceKey.FromPrivateScalar(mgrKey.ExportPrivateScalar()),
                  mgrStore, mgrTrust, Function() scopeA, managerPipe,
                  prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(ServerA, PinA, "alice", "AAAA1111"))),
              vwrServer As New ExchangeCircleLocalHandoverServer(
                  vwrDevId,
                  Function() ExchangeDeviceKey.FromPrivateScalar(vwrKey.ExportPrivateScalar()),
                  vwrStore, vwrTrust, Function() scopeB, viewerPipe,
                  prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(ServerB, PinB, "bob", "BBBB2222")))
            mgrServer.Start()
            vwrServer.Start()

            ' FirstPipeInstance still refuses a duplicate server on the viewer pipe.
            Using duplicate As New ExchangeCircleLocalHandoverServer(
                vwrDevId,
                Function() ExchangeDeviceKey.FromPrivateScalar(vwrKey.ExportPrivateScalar()),
                vwrStore, vwrTrust, Function() scopeB, viewerPipe)
                Assert.Throws(Of IOException)(Sub() duplicate.Start())
            End Using

            Dim vwrClient As New ExchangeCircleLocalHandoverClient(viewerPipe)
            Using enrollRes As ExchangeCircleLocalEnrollResult = Await vwrClient.RequestEnrollInfoAsync(CancellationToken.None)
                Assert.True(enrollRes.Succeeded)
                Assert.Equal(ServerB, enrollRes.Info.Endpoint)
                Assert.Equal("bob", enrollRes.Info.Login)
                Assert.Equal("BBBB2222", enrollRes.Info.PairingCode)
            End Using

            Dim joinRes As ExchangeCircleLocalJoinResult = Await vwrClient.RequestLocalJoinAsync(
                joinerDevId, joinerKey.Kem, {ExchangeCircleConstants.CapabilityE2e, ExchangeCircleConstants.CapabilityCircle}, scopeBText, CancellationToken.None)
            Assert.True(joinRes.Succeeded)
            Assert.Equal(vwrDevId, joinRes.Reply.InviterDeviceId)

            Using committed As ExchangeCircleJoinCompleteResult = ExchangeCircleLocalHandoverClient.VerifyAndCommitLocalJoin(
                joinRes.Reply, scopeB, joinerDevId, joinerKey, joinerTrust, targetStore)
                Assert.True(committed.Succeeded)
                Assert.Equal(vwrState.CircleId, committed.State.CircleId)
                Assert.True(targetStore.Exists())
            End Using

            ' Manager pipe remains unaffected and continues serving account A.
            Dim mgrClient As New ExchangeCircleLocalHandoverClient(managerPipe)
            Using mgrEnroll As ExchangeCircleLocalEnrollResult = Await mgrClient.RequestEnrollInfoAsync(CancellationToken.None)
                Assert.True(mgrEnroll.Succeeded)
                Assert.Equal(ServerA, mgrEnroll.Info.Endpoint)
                Assert.Equal("alice", mgrEnroll.Info.Login)
                Assert.Equal("AAAA1111", mgrEnroll.Info.PairingCode)
            End Using
        End Using
    End Function

    Private Shared Async Function TryLiveHostPipePairAsync(hostManagerPipe As String, hostViewerPipe As String) As Task
        Dim scopeA As Byte() = MakeServerScope(ServerA, "alice")
        Dim scopeB As Byte() = MakeServerScope(ServerB, "bob")
        Dim mgrStore As New ExchangeMemoryCircleStore()
        Dim vwrStore As New ExchangeMemoryCircleStore()
        Assert.True(mgrStore.Save(MakeCircleState()))
        Assert.True(vwrStore.Save(MakeCircleState()))

        Using mgrKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              vwrKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              mgrServer As New ExchangeCircleLocalHandoverServer(
                  ExchangeIds.NewId(),
                  Function() ExchangeDeviceKey.FromPrivateScalar(mgrKey.ExportPrivateScalar()),
                  mgrStore, New ExchangeMemorySealedTrustStore(), Function() scopeA, hostManagerPipe,
                  prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(ServerA, PinA, "alice", "AAAA2345"))),
              vwrServer As New ExchangeCircleLocalHandoverServer(
                  ExchangeIds.NewId(),
                  Function() ExchangeDeviceKey.FromPrivateScalar(vwrKey.ExportPrivateScalar()),
                  vwrStore, New ExchangeMemorySealedTrustStore(), Function() scopeB, hostViewerPipe,
                  prepareEnrollAsync:=Function(ct) Task.FromResult(New ExchangeCircleLocalEnrollInfo(ServerB, PinB, "bob", "BBBB2345")))
            Try
                mgrServer.Start()
                vwrServer.Start()
            Catch ex As IOException
                ' A live Share Manager or Viewer process already holds one of the host pipes.
                Return
            End Try

            Dim vwrClient As New ExchangeCircleLocalHandoverClient(hostViewerPipe)
            Using res As ExchangeCircleLocalEnrollResult = Await vwrClient.RequestEnrollInfoAsync(CancellationToken.None)
                Assert.True(res.Succeeded)
                Assert.Equal(ServerB, res.Info.Endpoint)
            End Using
        End Using
    End Function

End Class
#End If
