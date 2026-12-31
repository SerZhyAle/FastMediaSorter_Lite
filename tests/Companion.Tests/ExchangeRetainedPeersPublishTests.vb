Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' DEVICE-EXCHANGE 1.46 section 70 item JG (REMOTE-CONTROL 0.31 rule 35 / case R30):
''' Share Manager distinguishes hand-published folders from the personal base offering when sealing
''' `sealedAccess` to retained peers.
''' </summary>
<Collection("Exchange device host")>
Public Class ExchangeRetainedPeersPublishTests

    Private Const Fp As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"

    Private NotInheritable Class TestPeer
        Implements IDisposable

        Public ReadOnly Id As String
        Public ReadOnly Key As ExchangeDeviceKey = ExchangeDeviceKey.Generate()

        Public Sub New(letter As Char)
            Id = ExchangeWireTestKit.IdOf(letter)
        End Sub

        Public Function Record(Optional hasCircle As Boolean = False, Optional circleRecord As ExchangeCircleRecord = Nothing,
                               Optional roles As String() = Nothing, Optional hasCommand As Boolean = False) As String
            Dim o As New JsonObject()
            o("deviceId") = Id
            o("deviceName") = "Peer"
            o("product") = "fms-windows"
            o("presence") = "online"
            Dim caps As New JsonArray()
            caps.Add(JsonValue.Create(ExchangeSealedNames.CapabilityE2e))
            If hasCircle Then caps.Add(JsonValue.Create(ExchangeCircleConstants.CapabilityCircle))
            If hasCommand Then caps.Add(JsonValue.Create(ExchangeCommandDeclaration.Capability))
            o("capabilities") = caps
            If roles IsNot Nothing Then
                Dim roleArr As New JsonArray()
                For Each roleName As String In roles
                    roleArr.Add(JsonValue.Create(roleName))
                Next
                o("roles") = roleArr
            End If
            Dim k As New JsonObject()
            k("v") = 1
            k("kem") = Key.Kem
            o("e2eKey") = k
            If circleRecord IsNot Nothing Then o("circle") = JsonNode.Parse(circleRecord.ToJson())
            Return o.ToJsonString()
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Key.Dispose()
        End Sub
    End Class

    Private NotInheritable Class MemoryAccessModeStore
        Implements IExchangeAccessModeStore

        Private _mode As RemoteControlAccessMode = RemoteControlAccessMode.Strict
        Public Event Changed As EventHandler Implements IExchangeAccessModeStore.Changed

        Public ReadOnly Property Mode As RemoteControlAccessMode Implements IExchangeAccessModeStore.Mode
            Get
                Return _mode
            End Get
        End Property

        Public Sub SetMode(mode As RemoteControlAccessMode)
            _mode = mode
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub
    End Class

    Private Shared Function AddresseesOf(recordJson As String) As String()
        Using doc As JsonDocument = JsonDocument.Parse(recordJson)
            Dim box As ExchangeSealedBox = Nothing
            Assert.True(ExchangeSealedBox.TryParse(doc.RootElement.GetProperty("sealedAccess").GetRawText(), box))
            Return box.Keys.Select(Function(k) k.ToDeviceId).OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
        End Using
    End Function

    Private Shared Function NewCircleState() As ExchangeCircleState
        Dim idRaw(ExchangeCircleConstants.CircleIdBytes - 1) As Byte
        Random.Shared.NextBytes(idRaw)
        Dim secret(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Random.Shared.NextBytes(secret)
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(ExchangeCircleCrypto.EncodeBase64Url(idRaw), secret, 1UI, "", Array.Empty(Of String)(), state))
        Return state
    End Function

    <Fact>
    Public Sub Plan_marks_only_hand_published_roots_for_retained_peers_in_personal_mode()
        Dim status As WorkerStatus = ExchangePublisherTests.Kit.StatusOf("C", "Photos")
        status.Roots(0).hostPath = "C:\"
        status.Roots(1).hostPath = "D:\Photos"
        Dim ownId As String = ExchangeWireTestKit.IdOf("O"c)

        ' Pure personal base offering -> IncludeRetainedPeers = False
        Dim basePlan As ExchangePublishPlan = ExchangePublishPlan.Build(New ExchangePublishInputs With {
            .Publish = True, .PersonalActive = True, .StrictPublish = False, .Status = status, .DeviceId = ownId,
            .LanFallback = "10.0.0.2"})
        Assert.Equal(ExchangePublishBlock.None, basePlan.Block)
        Assert.All(basePlan.Shares, Sub(s) Assert.False(s.IncludeRetainedPeers))

        ' Explicit PublishedFolders -> only listed folder gets retained peers
        Dim explicitPlan As ExchangePublishPlan = ExchangePublishPlan.Build(New ExchangePublishInputs With {
            .Publish = True, .PersonalActive = True, .StrictPublish = False, .PublishedFolders = {"D:\Photos"},
            .Status = status, .DeviceId = ownId, .LanFallback = "10.0.0.2"})
        Assert.False(explicitPlan.Find("C").IncludeRetainedPeers)
        Assert.True(explicitPlan.Find("Photos").IncludeRetainedPeers)

        ' StrictPublish + ManualSharedFolders -> only manual folder gets retained peers; base drive does not
        Dim manualPlan As ExchangePublishPlan = ExchangePublishPlan.Build(New ExchangePublishInputs With {
            .Publish = True, .PersonalActive = True, .StrictPublish = True, .ManualSharedFolders = {"D:\Photos"},
            .Status = status, .DeviceId = ownId, .LanFallback = "10.0.0.2"})
        Assert.False(manualPlan.Find("C").IncludeRetainedPeers)
        Assert.True(manualPlan.Find("Photos").IncludeRetainedPeers)

        ' Strict mode unchanged -> True for all
        Dim strictPlan As ExchangePublishPlan = ExchangePublishPlan.Build(New ExchangePublishInputs With {
            .Publish = True, .PersonalActive = False, .StrictPublish = True,
            .Status = status, .DeviceId = ownId, .LanFallback = "10.0.0.2"})
        Assert.All(strictPlan.Shares, Sub(s) Assert.True(s.IncludeRetainedPeers))
    End Sub

    <Fact>
    Public Async Function Publisher_seals_hand_published_folder_to_retained_peer_and_withholds_personal_base_offering() As Task
        Using oldPeer As New TestPeer("P"c), member As New TestPeer("M"c), postLink As New TestPeer("N"c), circleState As ExchangeCircleState = NewCircleState()
            Using acc As New ExchangeStubAccount()
                acc.Features = {"directory", "tunnel", "pairing", ExchangeSealedNames.FeatureSealed, ExchangeWire.FeatureCircle}
                acc.ListEnrolledDevices = True
                acc.Devices.Add(oldPeer.Record())

                Dim scopeBytes As Byte() = Nothing
                Assert.True(ExchangeCircleCrypto.TryBuildServerScope("203.0.113.5:22022", "", ExchangeStubAccount.Login, scopeBytes))

                Using kit As New ExchangePublisherTests.Kit()
                    Dim modeStore As New MemoryAccessModeStore()
                    Dim circleStore As New ExchangeMemoryCircleStore()
                    Dim trustStore As New ExchangeMemorySealedTrustStore()
                    Dim retainedStore As New ExchangeMemoryRetainedPeersStore()
                    kit.Rig.Ports.AccessMode = modeStore
                    kit.Rig.Ports.CircleStore = circleStore
                    kit.Rig.Ports.SealedTrust = trustStore
                    kit.Rig.Ports.RetainedPeers = retainedStore

                    Dim status As WorkerStatus = ExchangePublisherTests.Kit.StatusOf("C", "Photos")
                    status.Roots(0).hostPath = "C:\"
                    status.Roots(1).hostPath = "D:\Photos"
                    kit.Status = status

                    Dim personalActive As Boolean = False
                    Dim pubOpts As New ExchangePublisherOptions With {
                        .Settings = kit.Settings,
                        .Store = kit.Store,
                        .GetStatus = Function() Task.FromResult(kit.Status),
                        .LanOnly = Function() False,
                        .LanFallback = Function() "10.0.0.2",
                        .HasPin = Function(p) False,
                        .LabelFor = Function(p) "",
                        .Log = Sub(line)
                               End Sub,
                        .DebounceMs = 40,
                        .PollMs = 60,
                        .StatusTimeoutMs = 2000,
                        .PublishTimeoutMs = 4000,
                        .IsPersonalCircleActive = Function() personalActive,
                        .ManualSharedFolders = Function() New String() {"D:\Photos"}}

                    Using pub As New ExchangePublisher(pubOpts)
                        kit.Rig.Ports.Producer = pub
                        kit.Settings.SetPublishShares(True)
                        Using agent As ExchangeDeviceAgent = Await ExchangePublisherTests.EnrollOnlineAsync(kit, acc, sealedServer:=False)
                            Dim producerId As String = agent.GetStatus().DeviceId
                            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() acc.PublishedNow().Count = 2))
                            Assert.Equal(oldPeer.Key.Kem, trustStore.TryGet(producerId, oldPeer.Id))

                            ' Transition into personal mode with verified circle member and post-link non-circle-v1 peer.
                            Dim memberCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(circleState, scopeBytes, member.Id, member.Key.Kem)
                            Assert.True(circleStore.Save(circleState))
                            acc.Devices.Add(member.Record(True, memberCircle))
                            acc.Devices.Add(postLink.Record())
                            personalActive = True
                            modeStore.SetMode(RemoteControlAccessMode.Personal)
                            Await acc.PushDirectoryAsync()

                            Dim expectedManual As String() = {producerId, member.Id, oldPeer.Id}.OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()
                            Dim expectedBase As String() = {producerId, member.Id}.OrderBy(Function(s) s, StringComparer.Ordinal).ToArray()

                            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function()
                                                                                     Dim photos As String = ExchangePublisherTests.Latest(acc, "Photos")
                                                                                     Dim driveC As String = ExchangePublisherTests.Latest(acc, "C")
                                                                                     If photos Is Nothing OrElse driveC Is Nothing Then Return False
                                                                                     Return AddresseesOf(photos).SequenceEqual(expectedManual) AndAlso
                                                                                            AddresseesOf(driveC).SequenceEqual(expectedBase)
                                                                                 End Function))
                            Assert.DoesNotContain(postLink.Id, AddresseesOf(ExchangePublisherTests.Latest(acc, "Photos")))
                            Assert.DoesNotContain(postLink.Id, AddresseesOf(ExchangePublisherTests.Latest(acc, "C")))
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Mixed_account_SendFilesAsync_allows_retained_peer_past_eligibility_and_rejects_post_link_peer() As Task
        Dim tempFile As String = Path.Combine(Path.GetTempPath(), "fms-jh-" & Guid.NewGuid().ToString("N") & ".txt")
        File.WriteAllText(tempFile, "hello")
        Try
            Using oldPeer As New TestPeer("P"c), member As New TestPeer("M"c), postLink As New TestPeer("N"c), circleState As ExchangeCircleState = NewCircleState()
                Using acc As New ExchangeStubAccount()
                    acc.Features = {"directory", "tunnel", "pairing", ExchangeSealedNames.FeatureSealed, ExchangeWire.FeatureCircle, ExchangeWire.FeatureFiles, "command"}
                    acc.ListEnrolledDevices = True
                    acc.Devices.Add(oldPeer.Record(roles:={ExchangeWire.RoleFileInbox}, hasCommand:=True))

                    Dim scopeBytes As Byte() = Nothing
                    Assert.True(ExchangeCircleCrypto.TryBuildServerScope("203.0.113.5:22022", "", ExchangeStubAccount.Login, scopeBytes))

                    Using kit As New ExchangePublisherTests.Kit()
                        Dim modeStore As New MemoryAccessModeStore()
                        Dim circleStore As New ExchangeMemoryCircleStore()
                        Dim trustStore As New ExchangeMemorySealedTrustStore()
                        Dim retainedStore As New ExchangeMemoryRetainedPeersStore()
                        kit.Rig.Ports.AccessMode = modeStore
                        kit.Rig.Ports.CircleStore = circleStore
                        kit.Rig.Ports.SealedTrust = trustStore
                        kit.Rig.Ports.RetainedPeers = retainedStore

                        Using agent As ExchangeDeviceAgent = Await ExchangePublisherTests.EnrollOnlineAsync(kit, acc, sealedServer:=False)
                            Dim ownId As String = agent.GetStatus().DeviceId
                            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() trustStore.TryGet(ownId, oldPeer.Id) = oldPeer.Key.Kem))

                            Dim memberCircle As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(circleState, scopeBytes, member.Id, member.Key.Kem)
                            Assert.True(circleStore.Save(circleState))
                            acc.Devices.Add(member.Record(True, memberCircle, roles:={ExchangeWire.RoleFileInbox}, hasCommand:=True))
                            acc.Devices.Add(postLink.Record(roles:={ExchangeWire.RoleFileInbox}, hasCommand:=True))
                            modeStore.SetMode(RemoteControlAccessMode.Personal)
                            Await acc.PushDirectoryAsync()

                            Assert.True(Await ExchangeStubAccount.WaitUntilAsync(Function() trustStore.TryGet(ownId, member.Id) = member.Key.Kem))

                            Dim postRes As ExchangeFileSendResult = Await SendOnceOnlineAsync(agent, postLink.Id, tempFile, CancellationToken.None)
                            Assert.Equal(ExchangeFileSendOutcome.TargetNotEligible, postRes.Outcome)
                            Assert.Equal("no-receiver", postRes.RefusalReason)
                            Assert.Equal("", trustStore.TryGet(ownId, postLink.Id))

                            ' Stub account does not serve file-put data streams, so a retained peer clears TargetNotEligible
                            ' and then waits for an answer that never comes: three seconds of it are enough.
                            Using enough As New CancellationTokenSource(3000)
                                Dim oldRes As ExchangeFileSendResult = Await SendOnceOnlineAsync(agent, oldPeer.Id, tempFile, enough.Token)
                                Assert.NotEqual(ExchangeFileSendOutcome.TargetNotEligible, oldRes.Outcome)
                                Assert.NotEqual(ExchangeFileSendOutcome.Offline, oldRes.Outcome)
                            End Using
                        End Using
                    End Using
                End Using
            End Using
        Finally
            If File.Exists(tempFile) Then File.Delete(tempFile)
        End Try
    End Function

    ''' <summary>A mode change presents the declaration again: the agent closes its stream and opens a new one, so for a moment it is
    ''' offline by design and refuses every send with that word. The answer under test is the first one given while online.</summary>
    Private Shared Async Function SendOnceOnlineAsync(agent As ExchangeDeviceAgent, targetId As String, filePath As String, ct As CancellationToken) As Task(Of ExchangeFileSendResult)
        Dim deadline As Long = Environment.TickCount64 + 10000
        Do
            Dim result As ExchangeFileSendResult = Await agent.SendFilesAsync(targetId, {filePath}, False, 5, ct)
            If result.Outcome <> ExchangeFileSendOutcome.Offline OrElse Environment.TickCount64 > deadline Then Return result
            Await Task.Delay(25)
        Loop
    End Function

End Class
