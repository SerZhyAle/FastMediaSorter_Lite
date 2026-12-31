Option Strict On

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0735: WORKER-IPC 0.19 client DTOs, capability-driven OutwardAccessFeatures,
''' GrantLoginHelper, ExchangePublisher per-grant link caller, and ExchangeDeviceAgent
''' guest grant per-grant login caller.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class WorkerGrantLoginsTests

    Private Const Fp As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"
    Private Const SharedWorkerPassword As String = "Zk7PmQ2wXr9TzS4vGnHb3JdL"

    Private Shared Function Wire(req As WorkerRequest) As String
        Return Encoding.UTF8.GetString(WorkerIpc.SerializeRequest(req))
    End Function

    ' --- WORKER-IPC 0.19 status, requests & responses ----------------------------------------------

    <Fact>
    Public Sub Status_GrantLoginsSupported_BindsAndDefaultsToFalse()
        Dim absent As WorkerStatus = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":true,""status"":{""running"":true,""listenPort"":2222,""roots"":[]}}").Status
        Assert.False(absent.GrantLoginsSupported)

        Dim disabled As WorkerStatus = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":true,""status"":{""running"":true,""listenPort"":2222,""roots"":[],""grantLoginsSupported"":false}}").Status
        Assert.False(disabled.GrantLoginsSupported)

        Dim enabled As WorkerStatus = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":true,""status"":{""running"":true,""listenPort"":2222,""roots"":[],""grantLoginsSupported"":true}}").Status
        Assert.True(enabled.GrantLoginsSupported)
    End Sub

    <Fact>
    Public Sub GrantLoginRequests_HaveExactWireShapes()
        Dim createJson As String = Wire(New WorkerRequest With {
            .type = "CreateGrantLogin",
            .root = "Photos",
            .login = "g-123",
            .password = "SecretPass12345678901234"
        })
        Assert.Contains("""schemaVersion"":1", createJson)
        Assert.Contains("""type"":""CreateGrantLogin""", createJson)
        Assert.Contains("""root"":""Photos""", createJson)
        Assert.Contains("""login"":""g-123""", createJson)
        Assert.Contains("""password"":""SecretPass12345678901234""", createJson)
        Assert.DoesNotContain("""folders""", createJson)

        Dim listJson As String = Wire(New WorkerRequest With {.type = "ListGrantLogins"})
        Assert.Equal("{""schemaVersion"":1,""type"":""ListGrantLogins""}", listJson)

        Dim revokeJson As String = Wire(New WorkerRequest With {.type = "RevokeGrantLogin", .login = "g-123"})
        Assert.Equal("{""schemaVersion"":1,""type"":""RevokeGrantLogin"",""login"":""g-123""}", revokeJson)
    End Sub

    <Fact>
    Public Sub GrantLoginResponses_Bind_AndToStringHidesFields()
        Dim created As WorkerResponse = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":true,""grantLogin"":{""login"":""l-abc"",""root"":""Photos""}}")
        Assert.True(created.Ok)
        Assert.NotNull(created.GrantLogin)
        Assert.Equal("l-abc", created.GrantLogin.Login)
        Assert.Equal("Photos", created.GrantLogin.Root)
        Assert.Equal("WorkerGrantLogin", created.GrantLogin.ToString())

        Dim listed As WorkerResponse = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":true,""grantLogins"":[{""login"":""g-1"",""root"":""Photos""},{""login"":""l-2"",""root"":""Videos""}]}")
        Assert.True(listed.Ok)
        Assert.Equal(2, listed.GrantLogins.Count)
        Assert.Equal("g-1", listed.GrantLogins(0).Login)
        Assert.Equal("Videos", listed.GrantLogins(1).Root)
    End Sub

    <Theory>
    <InlineData("root-not-shared")>
    <InlineData("name-taken")>
    <InlineData("password-policy")>
    <InlineData("unknown-login")>
    <InlineData("other")>
    Public Sub ErrorKind_KnownTokensBindAsThemselves(kind As String)
        Dim resp As WorkerResponse = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":false,""error"":""refused"",""errorKind"":""" & kind & """}")
        Assert.False(resp.Ok)
        Assert.True(resp.HasErrorKind)
        Assert.Equal(kind, resp.ErrorKind)
        Assert.Equal(kind, resp.ErrorKindRaw)
    End Sub

    <Theory>
    <InlineData("weird-token")>
    <InlineData("NAME-TAKEN")>
    <InlineData("")>
    Public Sub ErrorKind_UnknownStringNormalizesToOther(kind As String)
        Dim resp As WorkerResponse = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":false,""error"":""refused"",""errorKind"":""" & kind & """}")
        Assert.False(resp.Ok)
        Assert.True(resp.HasErrorKind)
        Assert.Equal(GrantLoginErrorKinds.Other, resp.ErrorKind)
        Assert.Equal(kind, resp.ErrorKindRaw)
    End Sub

    <Theory>
    <InlineData("42")>
    <InlineData("true")>
    <InlineData("{""x"":1}")>
    Public Sub ErrorKind_NonStringJsonReadsAsOtherWithoutFailingParse(literal As String)
        Dim resp As WorkerResponse = WorkerIpc.ParseResponse(
            "{""schemaVersion"":1,""ok"":false,""error"":""refused"",""errorKind"":" & literal & "}")
        Assert.False(resp.Ok)
        Assert.True(resp.HasErrorKind)
        Assert.Equal(GrantLoginErrorKinds.Other, resp.ErrorKind)
    End Sub

    <Fact>
    Public Sub ErrorKind_AbsentOrNullLeavesHasErrorKindFalse()
        Dim absent As WorkerResponse = WorkerIpc.ParseResponse("{""schemaVersion"":1,""ok"":false,""error"":""refused""}")
        Assert.False(absent.HasErrorKind)
        Assert.Equal(GrantLoginErrorKinds.None, absent.ErrorKind)

        Dim nulled As WorkerResponse = WorkerIpc.ParseResponse("{""schemaVersion"":1,""ok"":false,""error"":""refused"",""errorKind"":null}")
        Assert.False(nulled.HasErrorKind)
        Assert.Equal(GrantLoginErrorKinds.None, nulled.ErrorKind)
    End Sub

    ' --- capability-driven OutwardAccessFeatures --------------------------------------------------

    <Fact>
    Public Sub OutwardAccessFeatures_FollowsWorkerGrantLoginsSupported()
        OutwardAccessFeatures.ResetWorkerSupportForTesting()
        Try
            Assert.False(OutwardAccessFeatures.Offered)
            Assert.False(OutwardAccessFeatures.IsOffered())

            OutwardAccessFeatures.ObserveWorkerStatus(New WorkerStatus With {.GrantLoginsSupported = True})
            Assert.True(OutwardAccessFeatures.IsOffered())

            Using OutwardAccessFeatures.ForFlow(False)
                Assert.False(OutwardAccessFeatures.IsOffered())
            End Using
            Assert.True(OutwardAccessFeatures.IsOffered())

            OutwardAccessFeatures.ObserveWorkerStatus(New WorkerStatus With {.GrantLoginsSupported = False})
            Assert.False(OutwardAccessFeatures.IsOffered())
        Finally
            OutwardAccessFeatures.ResetWorkerSupportForTesting()
        End Try
    End Sub

    ' --- GrantLoginHelper -------------------------------------------------------------------------

    <Fact>
    Public Sub GrantLoginHelper_GeneratesStrongGuestPassword_NormalizesRoot_AndReplacesCredentials()
        Dim pw As String = GrantLoginHelper.GenerateGuestPassword()
        Assert.True(pw.Length >= GrantLoginHelper.MinGuestPasswordLength)
        Assert.DoesNotContain("=", pw)
        Assert.DoesNotContain("+", pw)
        Assert.DoesNotContain("/", pw)

        Assert.Equal("Photos", GrantLoginHelper.NormalizeVirtualRoot("/Photos"))
        Assert.Equal("Photos", GrantLoginHelper.NormalizeVirtualRoot("  \Photos\  "))
        Assert.Equal("", GrantLoginHelper.NormalizeVirtualRoot("/"))

        Dim sharedCode As New FmsSftpCode({"192.168.1.50"}, 2222, "fms", SharedWorkerPassword, Fp, "exchange.example:443", "q3Vb7YtK0xP2mN9sLfR4wA", False)
        Dim sharedAccess As String = ""
        Assert.True(ExchangeResourceAccess.TryBuild(sharedCode, "/Photos", sharedAccess))

        Dim grantAccess As String = ""
        Assert.True(GrantLoginHelper.ReplaceAccessCredentials(sharedAccess, "Photos", "g-grant1", pw, grantAccess))
        Dim parsed As ExchangeAccessInfo = Nothing
        Assert.True(ExchangeResourceAccess.TryRead(grantAccess, "Photos", parsed))
        Assert.Equal("g-grant1", parsed.Code.Username)
        Assert.Equal(pw, parsed.Code.Password)
        Assert.Equal("/Photos", parsed.Root)
        Assert.Equal(Fp, parsed.Code.Fingerprint)
        Assert.DoesNotContain(SharedWorkerPassword, grantAccess, StringComparison.Ordinal)

        Assert.True(GrantLoginHelper.IsRevokeSucceeded(New WorkerResponse With {.Ok = True}))
        Assert.True(GrantLoginHelper.IsRevokeSucceeded(New WorkerResponse With {.Ok = False, .ErrorKind = GrantLoginErrorKinds.UnknownLogin}))
        Assert.False(GrantLoginHelper.IsRevokeSucceeded(New WorkerResponse With {.Ok = False, .ErrorKind = GrantLoginErrorKinds.Other}))
        Assert.False(GrantLoginHelper.IsRevokeSucceeded(Nothing))
    End Sub

    <Fact>
    Public Sub GrantLoginHelper_CountsLinkPasswordInRunes_NotUtf16Units()
        Assert.Equal(0, GrantLoginHelper.PasswordRuneCount(Nothing))
        Assert.Equal(0, GrantLoginHelper.PasswordRuneCount(""))
        Assert.False(GrantLoginHelper.MeetsLinkPasswordPolicy(Nothing))
        Assert.False(GrantLoginHelper.MeetsLinkPasswordPolicy(""))

        Assert.Equal(7, GrantLoginHelper.PasswordRuneCount("1234567"))
        Assert.False(GrantLoginHelper.MeetsLinkPasswordPolicy("1234567"))
        Assert.Equal(8, GrantLoginHelper.PasswordRuneCount("12345678"))
        Assert.True(GrantLoginHelper.MeetsLinkPasswordPolicy("12345678"))

        Dim fourEmoji As String = String.Concat(Enumerable.Repeat(ChrW(&HD83D) & ChrW(&HDE00), 4))
        Assert.Equal(8, fourEmoji.Length)
        Assert.Equal(4, GrantLoginHelper.PasswordRuneCount(fourEmoji))
        Assert.False(GrantLoginHelper.MeetsLinkPasswordPolicy(fourEmoji))

        Dim eightEmoji As String = String.Concat(Enumerable.Repeat(ChrW(&HD83D) & ChrW(&HDE00), 8))
        Assert.Equal(8, GrantLoginHelper.PasswordRuneCount(eightEmoji))
        Assert.True(GrantLoginHelper.MeetsLinkPasswordPolicy(eightEmoji))
    End Sub

    <Fact>
    Public Async Function Publisher_Rejects_FourEmojiPassword_And_EncryptedDiskRoot_BeforeCallingWorker() As Task
        Dim created As New ConcurrentQueue(Of Tuple(Of String, String, String))()
        Dim fourEmoji As String = String.Concat(Enumerable.Repeat(ChrW(&HD83D) & ChrW(&HDE00), 4))

        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Dim settingsPort As New ExchangeDeviceAgentTests.MemoryPort()
                Dim settings As New ExchangePublishSettings(settingsPort)
                settings.SetPublishShares(True)
                Dim store As New ExchangeProducerStore(rig.Folder, New ExchangeDeviceAgentTests.XorCipher())
                Dim status As WorkerStatus = WorkerStatusWithGrantLogins("Photos", "Vault")
                status.Roots(1).owner = "filedo"

                Dim options As New ExchangePublisherOptions With {
                    .Settings = settings,
                    .Store = store,
                    .GetStatus = Function() Task.FromResult(status),
                    .LanOnly = Function() False,
                    .LanFallback = Function() "10.0.0.2",
                    .HasPin = Function(p) False,
                    .Log = Sub(line) rig.Log.Enqueue(line),
                    .DebounceMs = 30,
                    .PollMs = 50,
                    .StatusTimeoutMs = 2000,
                    .PublishTimeoutMs = 4000,
                    .CreateGrantLogin = Function(root, login, pw)
                                            created.Enqueue(Tuple.Create(root, login, pw))
                                            Return Task.FromResult(New WorkerResponse With {.Ok = True})
                                        End Function,
                    .IsPersonalCircleActive = Function() False,
                    .ManualSharedFolders = Function() Array.Empty(Of String)()
                }

                Using publisher As New ExchangePublisher(options)
                    rig.Ports.Producer = publisher
                    rig.Ports.DeviceKeys = New ExchangeMemoryDeviceKeyStore()
                    acc.Features = {"directory", "tunnel", "pairing", ExchangeSealedNames.FeatureSealed}
                    acc.ListEnrolledDevices = True

                    Using agent As ExchangeDeviceAgent = rig.NewAgent()
                        Dim enrolled As ExchangeEnrollResult = Await agent.EnrollAsync(rig.Request(acc), CancellationToken.None)
                        Assert.Equal(ExchangeEnrollOutcome.Enrolled, enrolled.Outcome)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() publisher.Snapshot.Rows.Count = 2 AndAlso
                                                                                        publisher.Snapshot.Rows.All(Function(r) r.State = ExchangePublishState.Published)))

                        Assert.False(publisher.Snapshot.RowFor("Photos").ExternalRoot)
                        Assert.True(publisher.Snapshot.RowFor("Vault").ExternalRoot)
                        Assert.Equal(New String() {"Photos"}, ExchangePublishingPageModel.Linkable(publisher.Snapshot).Select(Function(r) r.Name).ToArray())

                        Dim emojiRes As ExchangeLinkResult = Await publisher.CreateLinkAsync("Photos", CancellationToken.None, fourEmoji)
                        Assert.Equal(ExchangeLinkOutcome.Failed, emojiRes.Outcome)

                        Dim diskRes As ExchangeLinkResult = Await publisher.CreateLinkAsync("Vault", CancellationToken.None, "LinkPass-2026")
                        Assert.Equal(ExchangeLinkOutcome.Failed, diskRes.Outcome)

                        Assert.Empty(created)
                    End Using
                End Using
            End Using
        End Using
    End Function

    ' --- ExchangePublisher per-grant password links -----------------------------------------------

    Private Shared Function WorkerStatusWithGrantLogins(ParamArray names As String()) As WorkerStatus
        Dim roots As New List(Of ShareFolder)
        For Each n As String In names
            roots.Add(New ShareFolder With {.name = n, .hostPath = "C:\__fms_test__\" & n})
        Next
        Return New WorkerStatus With {
            .Running = True, .ListenPort = 2222, .Username = "fms", .Password = SharedWorkerPassword, .Fingerprint = Fp, .Roots = roots,
            .GrantLoginsSupported = True,
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.9", .ExternalPort = 2222}}
    End Function

    <Fact>
    Public Async Function Publisher_Creates_Rotates_AndRemoves_PerGrantLink_WithoutSharedLoginOrStoredPassword() As Task
        Dim created As New ConcurrentQueue(Of Tuple(Of String, String, String))()
        Dim revoked As New ConcurrentQueue(Of String)()
        Dim createOk As Boolean = True

        Using acc As New ExchangeStubAccount()
            Using rig As New ExchangeDeviceAgentTests.Rig()
                Dim settingsPort As New ExchangeDeviceAgentTests.MemoryPort()
                Dim settings As New ExchangePublishSettings(settingsPort)
                settings.SetPublishShares(True)
                Dim store As New ExchangeProducerStore(rig.Folder, New ExchangeDeviceAgentTests.XorCipher())
                Dim status As WorkerStatus = WorkerStatusWithGrantLogins("Photos")

                Dim options As New ExchangePublisherOptions With {
                    .Settings = settings,
                    .Store = store,
                    .GetStatus = Function() Task.FromResult(status),
                    .LanOnly = Function() False,
                    .LanFallback = Function() "10.0.0.2",
                    .HasPin = Function(p) False,
                    .Log = Sub(line) rig.Log.Enqueue(line),
                    .DebounceMs = 30,
                    .PollMs = 50,
                    .StatusTimeoutMs = 2000,
                    .PublishTimeoutMs = 4000,
                    .CreateGrantLogin = Function(root, login, pw)
                                            created.Enqueue(Tuple.Create(root, login, pw))
                                            Return Task.FromResult(New WorkerResponse With {.Ok = createOk})
                                        End Function,
                    .RevokeGrantLogin = Function(login)
                                            revoked.Enqueue(login)
                                            Return Task.FromResult(New WorkerResponse With {.Ok = True})
                                        End Function,
                    .IsPersonalCircleActive = Function() False,
                    .ManualSharedFolders = Function() Array.Empty(Of String)()
                }

                Using publisher As New ExchangePublisher(options)
                    rig.Ports.Producer = publisher
                    rig.Ports.DeviceKeys = New ExchangeMemoryDeviceKeyStore()
                    acc.Features = {"directory", "tunnel", "pairing", ExchangeSealedNames.FeatureSealed}
                    acc.ListEnrolledDevices = True

                    Using agent As ExchangeDeviceAgent = rig.NewAgent()
                        Dim enrolled As ExchangeEnrollResult = Await agent.EnrollAsync(rig.Request(acc), CancellationToken.None)
                        Assert.Equal(ExchangeEnrollOutcome.Enrolled, enrolled.Outcome)
                        Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() publisher.Snapshot.Rows.Count = 1 AndAlso
                                                                                        publisher.Snapshot.Rows(0).State = ExchangePublishState.Published))

                        ' Short password (< 8) is refused before calling the worker.
                        Dim tooShort As ExchangeLinkResult = Await publisher.CreateLinkAsync("Photos", CancellationToken.None, "short")
                        Assert.Equal(ExchangeLinkOutcome.Failed, tooShort.Outcome)
                        Assert.Empty(created)

                        ' Valid >= 8-char password creates a per-grant login on the worker and a link grant on the server.
                        Dim linkPass As String = "LinkPass-2026"
                        Dim resCreate As ExchangeLinkResult = Await publisher.CreateLinkAsync("Photos", CancellationToken.None, linkPass)
                        Assert.Equal(ExchangeLinkOutcome.Done, resCreate.Outcome)

                        Dim createdRow As Tuple(Of String, String, String) = Nothing
                        Assert.True(created.TryDequeue(createdRow))
                        Assert.Equal("Photos", createdRow.Item1)
                        Assert.StartsWith("l-", createdRow.Item2, StringComparison.Ordinal)
                        Assert.Equal(linkPass, createdRow.Item3)

                        ' Server received grant {kind:"link"} and the resource record itself carries NO shareId.
                        Assert.True(acc.GrantFrames.Count >= 1)
                        Dim linkGrantFrame As ExchangeEnvelope = acc.GrantFrames.ToArray()(0)
                        Assert.Equal("link", linkGrantFrame.Text("kind"))
                        Dim grantId As String = linkGrantFrame.Text("grantId")
                        Dim shareId As String = linkGrantFrame.Text("shareId")
                        Assert.True(ExchangeIds.IsValidId(grantId))
                        Assert.True(ExchangeIds.IsValidId(shareId))
                        Assert.Equal("l-" & grantId, createdRow.Item2)
                        Dim latestPub As String = acc.PublishLog().Last()
                        Assert.False(latestPub.Contains("""shareId""", StringComparison.Ordinal))

                        ' Outsider code uses the link login (not shared "fms") and carries no password.
                        Dim codeText As String = ""
                        Assert.True(publisher.TryGetLinkCode("Photos", codeText))
                        Dim parsedCode As FmsSftpCode = Nothing
                        Assert.True(FmsSftpCode.TryParse(codeText, parsedCode))
                        Assert.Equal(createdRow.Item2, parsedCode.Username)
                        Assert.True(String.IsNullOrEmpty(parsedCode.Password))
                        Assert.Equal(shareId, parsedCode.ShareId)

                        ' Persisted store keeps linkGrantId + linkLogin and never stores the plaintext password.
                        Dim savedEntry As ExchangeProducerEntry = store.Load(agent.GetStatus().DeviceId).Get("Photos")
                        Assert.NotNull(savedEntry)
                        Assert.Equal(grantId, savedEntry.LinkGrantId)
                        Assert.Equal(createdRow.Item2, savedEntry.LinkLogin)
                        Assert.Equal("", savedEntry.LinkPassword)

                        ' Rotating with empty password keeps the worker login and registers a new grantId + shareId.
                        Dim resRotate As ExchangeLinkResult = Await publisher.RotateLinkAsync("Photos", CancellationToken.None)
                        Assert.Equal(ExchangeLinkOutcome.Done, resRotate.Outcome)
                        Dim rotatedEntry As ExchangeProducerEntry = store.Load(agent.GetStatus().DeviceId).Get("Photos")
                        Assert.NotEqual(grantId, rotatedEntry.LinkGrantId)
                        Assert.NotEqual(shareId, rotatedEntry.ShareId)
                        Assert.Equal(createdRow.Item2, rotatedEntry.LinkLogin)

                        ' Removing revokes the worker login and sends ungrant.
                        Dim resRemove As ExchangeLinkResult = Await publisher.RemoveLinkAsync("Photos", CancellationToken.None)
                        Assert.Equal(ExchangeLinkOutcome.Done, resRemove.Outcome)
                        Dim revokedLogin As String = Nothing
                        Assert.True(revoked.TryDequeue(revokedLogin))
                        Assert.Equal(createdRow.Item2, revokedLogin)
                        Dim clearedEntry As ExchangeProducerEntry = store.Load(agent.GetStatus().DeviceId).Get("Photos")
                        Assert.Equal("", clearedEntry.ShareId)
                        Assert.Equal("", clearedEntry.LinkGrantId)
                        Assert.Equal("", clearedEntry.LinkLogin)

                        ' Worker refusal prevents link grant creation.
                        createOk = False
                        Dim refused As ExchangeLinkResult = Await publisher.CreateLinkAsync("Photos", CancellationToken.None, linkPass)
                        Assert.Equal(ExchangeLinkOutcome.Failed, refused.Outcome)
                    End Using
                End Using
            End Using
        End Using
    End Function

    ' --- ExchangeDeviceAgent guest grant per-grant login caller -----------------------------------

    <Fact>
    Public Async Function Agent_GuestResourceGrant_UsesConfinedPerGrantLogin_AndRevokesOnUngrant() As Task
        Dim created As New ConcurrentQueue(Of Tuple(Of String, String, String))()
        Dim revoked As New ConcurrentQueue(Of String)()
        Dim allowCreate As Boolean = True

        Using OutwardAccessFeatures.ForFlow(True)
            Using acc As New ExchangeStubAccount(), rig As New ExchangeDeviceAgentTests.Rig(), guestKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                rig.Ports.CreateGrantLogin = Function(root, login, pw)
                                                 created.Enqueue(Tuple.Create(root, login, pw))
                                                 Return Task.FromResult(New WorkerResponse With {.Ok = allowCreate})
                                             End Function
                rig.Ports.RevokeGrantLogin = Function(login)
                                                 revoked.Enqueue(login)
                                                 Return Task.FromResult(New WorkerResponse With {.Ok = True})
                                             End Function
                acc.Features = {"directory", "tunnel", "pairing", ExchangeSealedNames.FeatureSealed}
                acc.ListEnrolledDevices = True

                Using agent As ExchangeDeviceAgent = rig.NewAgent()
                    Dim enrolled As ExchangeEnrollResult = Await agent.EnrollAsync(rig.Request(acc), CancellationToken.None)
                    Assert.Equal(ExchangeEnrollOutcome.Enrolled, enrolled.Outcome)
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetStatus().State = ExchangeAgentState.Online))

                    Dim ownDeviceId As String = agent.GetStatus().DeviceId
                    Dim resourceId As String = ExchangeIds.NewId()
                    Dim sharedCode As New FmsSftpCode({"192.168.1.50"}, 2222, "fms", SharedWorkerPassword, Fp, "", "", False)
                    Dim sharedAccess As String = ""
                    Assert.True(ExchangeResourceAccess.TryBuild(sharedCode, "/Photos", sharedAccess))

                    Dim ownBox As String = ""
                    Dim keyStore As New ExchangeDeviceKeyStore(rig.Folder, Nothing)
                    Using ownKey As ExchangeDeviceKey = keyStore.TryLoad(ownDeviceId)
                        Assert.True(ExchangeSealedAccess.SealAccess(sharedAccess, resourceId, ownDeviceId, ownKey,
                                                                    agent.GetSealedRecipients().Recipients(), ownBox))
                    End Using
                    Dim resJson As String = ""
                    Assert.True(ExchangeResourceRecordBuilder.TryBuild(resourceId, ownDeviceId, "Photos", "", "", Nothing, DateTime.UtcNow, resJson,
                                                                       False, ownBox, Fp, "/Photos"))
                    acc.Resources.Add(resJson)
                    Await acc.PushDirectoryAsync()
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() agent.GetFullDirectory().Resources.Count = 1))

                    ' Issue guest grant; server asks for guest device box.
                    Assert.Equal("", Await agent.GrantGuestAsync("visitor", resourceId, False, False, CancellationToken.None))
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.GrantFrames.Count >= 1))
                    Dim regFrame As ExchangeEnvelope = acc.GrantFrames.ToArray()(0)
                    Dim grantId As String = regFrame.Text("grantId")
                    Dim guestDeviceId As String = "q3Vb7YtK0xP2mN9sLfR4wA"
                    Dim devices As String = "[{""deviceId"":""" & guestDeviceId & """,""deviceName"":""Visitor"",""e2eKey"":{""v"":1,""kem"":""" & guestKey.Kem & """}}]"

                    ' If worker refuses CreateGrantLogin, agent MUST NOT fall back to the shared login.
                    allowCreate = False
                    acc.Grants.Add("{""grantId"":""" & grantId & """,""guest"":""visitor"",""resourceId"":""" & resourceId & """,""devices"":" & devices & "}")
                    Await acc.PushDirectoryAsync()
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() created.Count >= 1))
                    Await Task.Delay(120)
                    Assert.Equal(1, acc.GrantFrames.Count)

                    ' When worker accepts CreateGrantLogin, agent seals the per-grant login (>= 24-char pw), never shared "fms".
                    allowCreate = True
                    While Not created.IsEmpty
                        Dim ignored As Tuple(Of String, String, String) = Nothing
                        created.TryDequeue(ignored)
                    End While
                    Assert.Equal("", Await agent.GrantGuestAsync("visitor", resourceId, False, False, CancellationToken.None))
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.GrantFrames.Count >= 2))

                    Dim createdLogin As Tuple(Of String, String, String) = Nothing
                    Assert.True(created.TryDequeue(createdLogin))
                    Assert.Equal("Photos", createdLogin.Item1)
                    Assert.Equal("g-" & grantId, createdLogin.Item2)
                    Assert.True(createdLogin.Item3.Length >= GrantLoginHelper.MinGuestPasswordLength)

                    Dim sealedFrame As ExchangeEnvelope = acc.GrantFrames.ToArray()(1)
                    Dim box As ExchangeSealedBox = Nothing
                    Assert.True(ExchangeSealedBox.TryParse(sealedFrame.Record("sealed"), box))
                    Dim opened = ExchangeSealedBoxes.Open(box, guestDeviceId, guestKey, ExchangeSealedContext.Grant(grantId), Function(id) box.FromKey)
                    Try
                        Assert.True(opened.Succeeded)
                        Dim payloadJson As String = Encoding.UTF8.GetString(opened.Payload)
                        Using doc = JsonDocument.Parse(payloadJson)
                            Dim grantedAccess As String = doc.RootElement.GetProperty("access").GetRawText()
                            Dim info As ExchangeAccessInfo = Nothing
                            Assert.True(ExchangeResourceAccess.TryRead(grantedAccess, "Photos", info))
                            Assert.Equal("g-" & grantId, info.Code.Username)
                            Assert.Equal(createdLogin.Item3, info.Code.Password)
                            Assert.DoesNotContain(SharedWorkerPassword, payloadJson, StringComparison.Ordinal)
                        End Using
                    Finally
                        opened.Wipe()
                    End Try

                    ' Ungranting revokes the per-grant login on the worker.
                    Assert.Equal("", Await agent.GrantGuestAsync("visitor", resourceId, False, True, CancellationToken.None))
                    Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() revoked.Count >= 1))
                    Dim revokedLogin As String = Nothing
                    Assert.True(revoked.TryDequeue(revokedLogin))
                    Assert.Equal("g-" & grantId, revokedLogin)
                End Using
            End Using
        End Using
    End Function

End Class
