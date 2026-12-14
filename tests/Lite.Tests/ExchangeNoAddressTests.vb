#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' FMSWIN-0773 (DEVICE-EXCHANGE item HO, ANYWHERE-ACCESS amendment M): a folder whose device gives no direct address - a phone on mobile data -
''' is a whole folder all the same. Held here:
'''   - it is attached, kept under a name nothing ever dials, and opened through the exchange server AT ONCE (a stopped clock proves the "at once");
'''   - the device leaving home and coming back changes where the folder is and says nothing; a changed key or password is still announced;
'''   - the name it is kept under finds it again after the addresses came back, and never becomes an address: not in a merge, an export or a test;
'''   - "attach everything listed" accounts for every folder of the list: attached, attached before, or left alone with a reason in words.
''' No socket but a loopback listener of the tunnel lease, no registry, no DPAPI.
''' </summary>
<Collection("Exchange viewer gate")>
Public Class ExchangeNoAddressTests

    Private Const Fp As String = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk"
    Private Const Fp2 As String = "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
    Private Const Rid As String = "EBESExQVFhcYGRobHB0eHw"
    Private Const Rid2 As String = "MDEyMzQ1Njc4OTo7PD0-Pw"
    Private Const Did As String = "AAECAwQFBgcICQoLDA0ODw"
    Private Const Own As String = "ICEiIyQlJicoKSorLC0uLw"
    Private Const Sid As String = "q3Vb7YtK0xP2mN9sLfR4wA"
    Private Const Password As String = "k7PmQ2wXr9TzS4vGnHb3JdLe"
    Private Const Home As String = "192.168.1.23"

    ' ------------------------------------------------------------------ doubles ----

    ''' <summary>A clock that stands still: whatever waits for a head-start or a retry never goes on.</summary>
    Private NotInheritable Class StoppedClock
        Implements IResolutionClock

        Public ReadOnly Property NowMs As Long Implements IResolutionClock.NowMs
            Get
                Return 0
            End Get
        End Property

        Public Function Delay(ms As Integer, ct As CancellationToken) As Task Implements IResolutionClock.Delay
            Dim source As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
            ct.Register(Sub() source.TrySetCanceled(ct))
            Return source.Task
        End Function
    End Class

    Private NotInheritable Class RecordingDialer
        Implements IEndpointDialer

        Friend ReadOnly Kinds As New List(Of String)
        Friend ReadOnly Hosts As New List(Of String)

        Public Function DialAsync(endpoint As FmsEndpoint, ct As CancellationToken) As Task(Of DialResult) Implements IEndpointDialer.DialAsync
            SyncLock Kinds
                Kinds.Add(endpoint.Kind)
                Hosts.Add(endpoint.Host)
            End SyncLock
            Return Task.FromResult(DialResult.Verified(New SftpProvider(New ResourceDescriptor With {.Kind = ResourceKind.Sftp}, "", Nothing)))
        End Function
    End Class

    Private NotInheritable Class ClosedOpener
        Implements IExchangeDataOpener

        Public Function OpenAsync(ct As CancellationToken) As Task(Of ExchangeOpenResult) Implements IExchangeDataOpener.OpenAsync
            Return Task.FromResult(ExchangeOpenResult.Failed(ExchangeOpenOutcome.Closed))
        End Function
    End Class

    Private NotInheritable Class FakeTunnel
        Implements IExchangeTunnelSource

        Friend Opened As Integer
        Friend Refusal As ExchangeTunnelOpen

        Public Function OpenAsync(ct As CancellationToken) As Task(Of ExchangeTunnelOpen) Implements IExchangeTunnelSource.OpenAsync
            Interlocked.Increment(Opened)
            If Refusal IsNot Nothing Then Return Task.FromResult(Refusal)
            Dim lease As New ExchangeTunnelLease(New ClosedOpener(), 0)
            lease.Start()
            Return Task.FromResult(New ExchangeTunnelOpen(lease, ExchangeTunnelFailure.None))
        End Function
    End Class

    Private NotInheritable Class NoSecrets
        Implements IResourceSecretStore

        Public Sub PutBlob(handle As String, protectedBlob As String) Implements IResourceSecretStore.PutBlob
        End Sub
        Public Function GetBlob(handle As String) As String Implements IResourceSecretStore.GetBlob
            Return ""
        End Function
        Public Sub DeleteBlob(handle As String) Implements IResourceSecretStore.DeleteBlob
        End Sub
        Public Function AllHandles() As IReadOnlyList(Of String) Implements IResourceSecretStore.AllHandles
            Return New List(Of String)()
        End Function
    End Class

    ' ------------------------------------------------------------------ material ----

    ''' <summary>What a device writes for one of its folders; no host = it has no address now.</summary>
    Private Shared Function AccessJson(Optional host As String = "", Optional password As String = Password, Optional fp As String = Fp) As String
        Dim json As String = Nothing
        Dim hosts As String() = If(host.Length = 0, Array.Empty(Of String)(), {host})
        Assert.True(ExchangeResourceAccess.TryBuild(New FmsSftpCode(hosts, 2022, "fms", password, fp, "", "", False), "/Camera", json))
        Return json
    End Function

    Private Shared Function Answer(json As String) As ExchangeAgentAccessResult
        Return New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Ok, "", json), json)
    End Function

    Private Shared Function Folder(Optional id As String = Rid, Optional name As String = "Camera", Optional deviceId As String = Did, Optional json As String = "",
                                   Optional presence As String = "online", Optional locked As Boolean = False, Optional kind As String = "sftp-share") As ExchangeResourceRecord
        Return New ExchangeResourceRecord("{}", id, deviceId, kind, name, presence, json, locked, If(locked, "pin-v1", ""))
    End Function

    Private Shared Function Device(Optional id As String = Did, Optional name As String = "Phone", Optional online As Boolean = True, Optional offlineReason As String = "") As ExchangeDeviceRecord
        Return New ExchangeDeviceRecord("{}", id, name, "fms-android", "", "", New List(Of String), If(online, "online", "offline"), "", offlineReason:=offlineReason)
    End Function

    Private Shared Function State(devices As IEnumerable(Of ExchangeDeviceRecord), folders As IEnumerable(Of ExchangeResourceRecord)) As ExchangeDevicesState
        Dim info As New ExchangeAgentStateInfo(True, ExchangeAgentState.Online, {"directory", "tunnel"}, Own, "This PC", "")
        Return New ExchangeDevicesState(ExchangeDevicesAvailability.Ready, info,
                                        New ExchangeDirectorySnapshot(4, devices.ToList(), folders.ToList(), New List(Of ExchangeBroadcastRecord)))
    End Function

    Private Shared Function DraftOf(json As String) As ExchangeAttachDraft
        Return ExchangeAttach.BuildDraft(Rid, Did, "Phone", "Camera", json, Function() "res:draft")
    End Function

    ''' <summary>The folder as "attach" stores it.</summary>
    Private Shared Async Function AttachedAsync(reg As ExchangeSyncTests.Registry, api As ExchangeSyncTests.FakeApi, json As String) As Task(Of ResourceDescriptor)
        api.Access(Rid) = Answer(json)
        Assert.Equal(ExchangeAttachOutcome.Attached, Await reg.Sync(api).AttachAsync(Folder(json:=json), "Phone", CancellationToken.None))
        Return reg.Items.Single()
    End Function

    Private Shared Async Function FollowAsync(reg As ExchangeSyncTests.Registry, api As ExchangeSyncTests.FakeApi, json As String) As Task(Of List(Of String))
        api.Access(Rid) = Answer(json)
        Dim now As ExchangeDevicesState = State({Device()}, {Folder(json:=json)})
        api.Snapshot = now.Snapshot
        Return Await reg.Sync(api).FollowAllAsync(now, CancellationToken.None)
    End Function

    ' ------------------------------------------------------------------ attaching ----

    <Fact>
    Public Async Function A_folder_without_an_address_is_attached_under_a_name_nothing_dials() As Task
        Dim reg As New ExchangeSyncTests.Registry()
        Dim stored As ResourceDescriptor = Await AttachedAsync(reg, New ExchangeSyncTests.FakeApi(), AccessJson())
        Assert.True(stored.NoDirectAddress)
        Assert.Equal("Camera", stored.DisplayName)
        Assert.Equal("/Camera", stored.RootPath)
        Assert.Equal(Fp, stored.PinnedFingerprint)
        Assert.Equal(Password, reg.Passwords(stored.Id))
        Assert.True(ResourceAddressNames.IsStandIn(stored.Host))
        Assert.Equal(ResourceAddressNames.StandInHost(stored), stored.Host)
        Assert.DoesNotContain(Rid, stored.Host, StringComparison.OrdinalIgnoreCase)           ' a hash of the id, never the id
        Assert.Empty(ResourceConnect.CandidatesOf(stored))
        Assert.Equal(Localization.T("через сервер обмена"), ResourceMessages.DisplayAddress(stored))
    End Function

    <Fact>
    Public Async Function The_flag_survives_the_registry_and_an_ordinary_resource_does_not_write_it() As Task
        Dim reg As New ExchangeSyncTests.Registry()
        Dim api As New ExchangeSyncTests.FakeApi()
        Dim away As ResourceDescriptor = Await AttachedAsync(reg, api, AccessJson())
        Dim json As String = ResourceRegistry.Serialize(reg.Items)
        Assert.Contains("NoDirectAddress", json, StringComparison.Ordinal)
        Assert.DoesNotContain(Password, json, StringComparison.Ordinal)
        Dim back As ResourceDescriptor = ResourceRegistry.Parse(json).Single()
        Assert.True(back.NoDirectAddress)
        Assert.Equal(away.Host, back.Host)

        Dim ordinary As New ResourceDescriptor With {.Id = "res:1", .Kind = ResourceKind.Sftp, .Host = Home, .Port = 22, .RootPath = "/"}
        Assert.DoesNotContain("NoDirectAddress", ResourceRegistry.Serialize({ordinary}), StringComparison.Ordinal)
    End Function

    <Fact>
    Public Async Function It_opens_through_the_server_at_once_and_nothing_else_is_dialled() As Task
        Dim reg As New ExchangeSyncTests.Registry()
        Dim stored As ResourceDescriptor = Await AttachedAsync(reg, New ExchangeSyncTests.FakeApi(), AccessJson())
        Dim dialer As New RecordingDialer()
        Dim tunnel As New FakeTunnel()
        ' the clock stands still: a tunnel that waited for its head-start would never be dialled
        Dim outcome As ConnectOutcome = Await ResourceConnect.ConnectAsync(stored, Password, Nothing, Nothing, Function() False, CancellationToken.None,
            dialerOverride:=dialer, tunnelSource:=tunnel, clockOverride:=New StoppedClock()).WaitAsync(TimeSpan.FromSeconds(4))
        Assert.True(outcome.Succeeded)
        Assert.Equal(1, tunnel.Opened)
        Assert.Equal({ExchangeTunnelRules.TunnelKind}, dialer.Kinds.ToArray())
        Assert.Equal({"127.0.0.1"}, dialer.Hosts.ToArray())                                    ' the lease's own loopback port, never the name
        DirectCast(outcome.Provider, IDisposable).Dispose()
    End Function

    <Fact>
    Public Async Function A_locked_folder_without_an_address_is_checked_through_the_server_before_it_is_kept() As Task
        Dim api As New ExchangeSyncTests.FakeApi()
        api.Access(Rid) = Answer(AccessJson())
        Dim reg As New ExchangeSyncTests.Registry()
        Dim dialer As New RecordingDialer()
        Dim tunnel As New FakeTunnel()
        Dim entryId As String = Guid.NewGuid().ToString("N")
        Dim sync As New ExchangeSync(api, AddressOf reg.Load, AddressOf reg.Commit, AddressOf reg.ReadPassword, AddressOf reg.NewId, entryId, dialer, Function(d) tunnel)
        Try
            Assert.Equal(ExchangeAttachOutcome.Attached,
                         Await sync.AttachAsync(Folder(json:=AccessJson(), locked:=True), "Phone", CancellationToken.None, "1234").WaitAsync(TimeSpan.FromSeconds(4)))
            Assert.Equal({ExchangeTunnelRules.TunnelKind}, dialer.Kinds.ToArray())
            Assert.True(reg.Items.Single().NoDirectAddress)
        Finally
            ResourcePinMemory.ForgetEntry(entryId)
        End Try
    End Function

    <Fact>
    Public Async Function A_signed_out_server_asks_for_the_sign_in_and_not_for_the_folders_password() As Task
        Dim reg As New ExchangeSyncTests.Registry()
        Dim stored As ResourceDescriptor = Await AttachedAsync(reg, New ExchangeSyncTests.FakeApi(), AccessJson())
        Dim tunnel As New FakeTunnel With {.Refusal = ExchangeTunnelOpen.Failed(ExchangeTunnelFailure.SignedOut)}
        Dim outcome As ConnectOutcome = Await ResourceConnect.ConnectAsync(stored, Password, Nothing, Nothing, Function() False, CancellationToken.None,
            dialerOverride:=New RecordingDialer(), tunnelSource:=tunnel, clockOverride:=New StoppedClock()).WaitAsync(TimeSpan.FromSeconds(4))
        Assert.False(outcome.Succeeded)
        Assert.True(ExchangeTunnelRules.NeedsSignIn(outcome.Failure))
        Assert.Equal(Localization.T("Чтобы открыть эту папку, войдите в сервер обмена ещё раз"), ResourceMessages.ForFailure(outcome.Failure))

        ' the share's own "wrong password" stays what it was
        Dim wrongPassword As New ResourceFailure(ResourceFailureKind.Auth)
        Assert.False(ExchangeTunnelRules.NeedsSignIn(wrongPassword))
        Assert.False(ExchangeTunnelRules.NeedsSignIn(Nothing))
        Assert.Equal(Localization.T("Сервер не принял логин или пароль"), ResourceMessages.ForFailure(wrongPassword))
    End Function

    ' ------------------------------------------------------------------ leaving home, coming back ----

    <Fact>
    Public Async Function Leaving_home_and_coming_back_is_followed_without_a_word() As Task
        Dim reg As New ExchangeSyncTests.Registry()
        Dim api As New ExchangeSyncTests.FakeApi()
        Dim atHome As ResourceDescriptor = Await AttachedAsync(reg, api, AccessJson(Home))
        Assert.False(atHome.NoDirectAddress)

        Assert.Equal({atHome.Id}, (Await FollowAsync(reg, api, AccessJson())).ToArray())
        Dim away As ResourceDescriptor = reg.Items.Single()
        Assert.True(away.NoDirectAddress)
        Assert.Equal(Home, away.Host)                                                          ' kept as the name: slots and places go on meaning it
        Assert.Empty(ResourceConnect.CandidatesOf(away))
        Assert.False(away.ExchangeNotice.GetValueOrDefault())
        Assert.Equal(2, reg.Commits)

        Assert.Empty(Await FollowAsync(reg, api, AccessJson()))                                ' still away: nothing to store
        Assert.Equal(2, reg.Commits)

        Await FollowAsync(reg, api, AccessJson("10.0.0.7"))
        Dim back As ResourceDescriptor = reg.Items.Single()
        Assert.False(back.NoDirectAddress)
        Assert.Equal("10.0.0.7", back.Host)
        Assert.Equal({"10.0.0.7"}, back.Endpoints.Select(Function(e) e.Host).ToArray())
        Assert.False(back.ExchangeNotice.GetValueOrDefault())
        Assert.Equal(atHome.Id, back.Id)
        Assert.Equal(Password, reg.Passwords(back.Id))
    End Function

    <Fact>
    Public Async Function A_changed_key_or_password_is_announced_even_when_the_addresses_left_too() As Task
        For Each json As String In {AccessJson(fp:=Fp2), AccessJson(password:="Nn9PmQ2wXr9TzS4vGnHb3Jd1")}
            Dim reg As New ExchangeSyncTests.Registry()
            Dim api As New ExchangeSyncTests.FakeApi()
            Await AttachedAsync(reg, api, AccessJson(Home))
            Await FollowAsync(reg, api, json)
            Assert.True(reg.Items.Single().NoDirectAddress)
            Assert.True(reg.Items.Single().ExchangeNotice.GetValueOrDefault())
        Next
    End Function

    ' ------------------------------------------------------------------ the name ----

    <Fact>
    Public Sub The_name_finds_the_folder_again_after_its_addresses_came_back()
        Dim away As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        Dim locator As String = ResourceLocator.Build(away, "/Camera/2026")
        Dim home As ResourceDescriptor = DraftOf(AccessJson(ExchangeNoAddressTests.Home)).Descriptor
        Dim other As New ResourceDescriptor With {.Id = "res:other", .Kind = ResourceKind.Sftp, .Host = ExchangeNoAddressTests.Home, .Port = 2022, .UserName = "fms",
                                                  .RootPath = "/", .Origin = ResourceOrigin.Exchange, .ExchangeResourceId = Rid2}
        For Each current As ResourceDescriptor In {away, home}
            Dim user As String = "", host As String = "", path As String = "/"
            Dim port As Integer = 0
            Assert.True(ResourceLocator.TryParse(locator, user, host, port, path))
            Assert.Same(current, ResourceMatching.FindForAddress({other, current}, host, port, user, path))
            Dim typed As ManagerAddressResult = ManagerAddress.Resolve(locator, {other, current})
            Assert.Equal(ManagerAddressKind.Ok, typed.Kind)
            Assert.Equal("/Camera/2026", typed.Location.DirectoryPath)
        Next
        Assert.Null(ResourceMatching.FindForAddress({other}, away.Host, away.Port, "fms", "/Camera"))
        Assert.Equal(ManagerAddressKind.UnknownResource, ManagerAddress.Resolve(locator, {other}).Kind)
    End Sub

    <Fact>
    Public Sub Merging_never_turns_the_name_into_an_address()
        Dim away As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        Dim home As ResourceDescriptor = DraftOf(AccessJson(ExchangeNoAddressTests.Home)).Descriptor
        ResourceRegistry.MergeInto(home, away)
        Assert.False(home.NoDirectAddress)
        Assert.Equal({ExchangeNoAddressTests.Home}, home.Endpoints.Select(Function(e) e.Host).ToArray())

        Dim again As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        ResourceRegistry.MergeInto(again, DraftOf(AccessJson(ExchangeNoAddressTests.Home)).Descriptor)
        Assert.False(again.NoDirectAddress)
        Assert.Equal(ExchangeNoAddressTests.Home, again.Host)
        Assert.DoesNotContain(again.Endpoints, Function(e) ResourceAddressNames.IsStandIn(e.Host))
    End Sub

    <Fact>
    Public Sub An_edit_keeps_the_way_and_letting_go_of_the_exchange_drops_it()
        Dim away As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        Dim renamed As ResourceDraftVerdict = ResourceDraftRules.Build(away, ResourceKind.Sftp, "  Trip  ", away.Host, "", away.Port, away.UserName, away.RootPath, False, False, True)
        Assert.True(renamed.Accepted)
        Assert.Equal("Trip", renamed.Descriptor.DisplayName)
        Assert.True(renamed.Descriptor.NoDirectAddress)
        Assert.Equal(Rid, renamed.Descriptor.ExchangeResourceId)
        ' an emptied name leaves the one it had: there is no address to fall back on
        Dim unnamed As ResourceDraftVerdict = ResourceDraftRules.Build(away, ResourceKind.Sftp, "", away.Host, "", away.Port, away.UserName, away.RootPath, False, False, True)
        Assert.Equal("Camera", unnamed.Descriptor.DisplayName)
        ResourceOrigin.Detach(renamed.Descriptor)
        Assert.False(renamed.Descriptor.NoDirectAddress)
    End Sub

    <Fact>
    Public Async Function The_test_of_such_a_folder_opens_it_and_asks_no_address() As Task
        Dim away As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        Dim opened As Integer = 0
        Dim probed As Integer = 0
        Dim tester As New ResourceTester(New NoSecrets(),
            Function(d As ResourceDescriptor, typed As String, ct As CancellationToken)
                opened += 1
                Return Task.FromResult(New ConnectOutcome(Nothing, New ResourceFailure(ResourceFailureKind.Auth, Nothing, "signed-out")))
            End Function,
            Function(host As String, port As Integer, ct As CancellationToken)
                probed += 1
                Return Task.FromResult(ProbeVerdict.SshOk)
            End Function)
        Dim verdict As TestVerdict = Await tester.TestAsync(away, Password, CancellationToken.None)
        Assert.Equal(1, opened)
        Assert.Equal(0, probed)
        Assert.False(verdict.Ok)
        Assert.Equal(Localization.T("Чтобы открыть эту папку, войдите в сервер обмена ещё раз"), verdict.Text)
    End Function

    <Fact>
    Public Sub It_cannot_be_exported_as_a_file_of_addresses()
        Dim away As ResourceDescriptor = DraftOf(AccessJson()).Descriptor
        Assert.Empty(FmsConfigExport.AccessPathsOf(away))
        Assert.Equal(FmsExportRefusal.NoAddress, FmsConfigExport.Export(away, False, New NoSecrets()).Refusal)
    End Sub

    ' ------------------------------------------------------------------ a pasted code ----

    Private Shared Function PastedCode(exchange As String, shareId As String, drive As Boolean) As String
        Dim text As String = Nothing
        Assert.True(New FmsSftpCode(Array.Empty(Of String)(), 2022, "fms", "pw", Fp, exchange, shareId, drive).TryBuild(text))
        Return text
    End Function

    <Fact>
    Public Sub A_pasted_code_with_only_the_server_becomes_a_link_that_opens_through_it()
        Using ExchangeFeatures.ForFlow(switchOn:=True, componentInstalled:=False, offered:=False)
            Dim read As FmsConfigReadResult = FmsSftpPlans.Read(PastedCode("exchange.example.net:22022", Sid, False))
            Assert.True(read.Succeeded)
            Assert.Empty(read.Plan.Endpoints)
            Dim seq As Integer = 0
            Dim preview As ImportPreview = ResourceImport.Preview(read.Plan, New List(Of ResourceDescriptor)(), Function()
                                                                                                                  seq += 1
                                                                                                                  Return "res:" & seq.ToString()
                                                                                                              End Function)
            Assert.True(preview.CanApply)
            Dim made As ResourceDescriptor = preview.Items.Single().Descriptor
            Assert.True(made.NoDirectAddress)
            Assert.True(ResourceOrigin.IsLink(made))
            Assert.Equal("exchange.example.net", made.TunnelHost)
            Assert.Equal("exchange.example.net", made.DisplayName)                             ' the one real name there is, not the stand-in
            Assert.True(ResourceAddressNames.IsStandIn(made.Host))
            Assert.Empty(ResourceConnect.CandidatesOf(made))
        End Using
    End Sub

    <Fact>
    Public Sub A_resource_already_in_the_list_keeps_its_addresses_when_a_code_without_any_comes()
        Using ExchangeFeatures.ForFlow(switchOn:=True, componentInstalled:=False, offered:=False)
            Dim known As New ResourceDescriptor With {.Id = "res:known", .Kind = ResourceKind.Sftp, .Host = Home, .Port = 2022, .UserName = "fms", .RootPath = "/",
                                                      .PinnedFingerprint = Fp, .DisplayName = "Phone"}
            Dim read As FmsConfigReadResult = FmsSftpPlans.Read(PastedCode("exchange.example.net:22022", Sid, False))
            Dim item As ImportItem = ResourceImport.Preview(read.Plan, {known}, Function() "res:new").Items.Single()
            Assert.True(item.IsUpdate)
            Assert.Equal(Home, item.Descriptor.Host)
            Assert.False(item.Descriptor.NoDirectAddress)
        End Using
    End Sub

    <Fact>
    Public Sub A_code_with_no_way_from_here_is_refused_in_words()
        Using ExchangeFeatures.ForFlow(switchOn:=True, componentInstalled:=False, offered:=False)
            Dim drive As FmsConfigReadResult = FmsSftpPlans.Read(PastedCode("", "", True))
            Assert.False(drive.Succeeded)
            Assert.Equal(FmsConfigFailure.NoUsableAccessPath, drive.Failure)
            Assert.False(String.IsNullOrWhiteSpace(drive.Detail))
        End Using
        Using ExchangeFeatures.ForFlow(switchOn:=False, componentInstalled:=False, offered:=False)
            Assert.Equal(FmsConfigFailure.NoUsableAccessPath, FmsSftpPlans.Read(PastedCode("exchange.example.net:22022", Sid, False)).Failure)
        End Using
    End Sub

    ' ------------------------------------------------------------------ "attach everything listed" ----

    <Fact>
    Public Async Function Attach_all_attaches_the_folder_without_an_address_and_names_the_one_it_cannot_use() As Task
        Dim api As New ExchangeSyncTests.FakeApi()
        api.Access(Rid) = Answer(AccessJson())
        api.Access(Rid2) = Answer("{""descriptor"":""FMSSFTP2:h=&p=2022&u=fms&pw=pw&bogus=1""}")
        Dim reg As New ExchangeSyncTests.Registry()
        Dim listed As ExchangeDevicesState = State({Device()}, {Folder(json:=AccessJson()), Folder(Rid2, "Music", json:="{}")})
        Dim result As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(listed, Nothing, CancellationToken.None)
        Assert.True(result.ListKnown)
        Assert.Equal(1, result.Attached)
        Assert.True(reg.Items.Single().NoDirectAddress)
        Dim left As ExchangeSkippedFolder = result.Skipped.Single()
        Assert.Equal("Music", left.FolderName)
        Assert.Equal("Phone", left.DeviceName)
        Assert.Equal(ExchangeAttachOutcome.Unusable, left.Outcome)
        Assert.Equal(Localization.TF("Подключено папок: {0}. Не подключено: {1}. Ниже - почему.", 1, 1), ExchangeEntryText.AttachAllLine(result))
        Assert.False(String.IsNullOrWhiteSpace(ExchangeResourceText.SkipReason(left)))
    End Function

    <Fact>
    Public Async Function Attach_all_says_why_for_every_folder_it_leaves() As Task
        Dim api As New ExchangeSyncTests.FakeApi()
        Dim ids As String() = {"AAAAAAAAAAAAAAAAAAAAAQ", "AAAAAAAAAAAAAAAAAAAAAg", "AAAAAAAAAAAAAAAAAAAAAw", "AAAAAAAAAAAAAAAAAAAABA", "AAAAAAAAAAAAAAAAAAAABQ", "AAAAAAAAAAAAAAAAAAAABg"}
        Const Off As String = "QEFCQ0RFRkdISUpLTE1OTw"
        Const Paused As String = "UFFSU1RVVldYWVpbXF1eXw"
        api.Access(ids(1)) = New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Refused, ExchangeAgentPipe.ErrorNoAccess, ""), "")
        api.Access(ids(2)) = New ExchangeAgentAccessResult(New ExchangeAgentReply(ExchangeAgentReplyKind.Refused, ExchangeAgentPipe.ErrorKeyChanged, ""), "")
        Dim listed As ExchangeDevicesState = State(
            {Device(), Device(Off, "Old phone", online:=False), Device(Paused, "Tablet", online:=False, offlineReason:=ExchangeWire.OfflineReasonTimeLimit), Device(Own, "This PC")},
            {Folder(ids(0), "Locked", json:=AccessJson(), locked:=True), Folder(ids(1), "Waiting"), Folder(ids(2), "Moved"),
             Folder(ids(3), "Asleep", Off, presence:="offline"), Folder(ids(4), "Paused", Paused, presence:="offline"), Folder(ids(5), "Mine", Own, AccessJson())})
        Dim reg As New ExchangeSyncTests.Registry()
        Dim result As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(listed, Nothing, CancellationToken.None)
        Assert.Equal(0, result.Attached)
        Assert.Empty(reg.Items)
        Assert.Equal({"Locked", "Waiting", "Moved", "Asleep", "Paused"}, result.Skipped.Select(Function(s) s.FolderName).ToArray())     ' this PC's own folder is not in the list
        Assert.Equal({ExchangeAttachOutcome.PinNeeded, ExchangeAttachOutcome.NoAccess, ExchangeAttachOutcome.KeyChanged, ExchangeAttachOutcome.NoAccess, ExchangeAttachOutcome.NoAccess},
                     result.Skipped.Select(Function(s) s.Outcome).ToArray())
        Assert.DoesNotContain(ids(3), api.AccessAsked)                                         ' an offline device is not asked
        Dim reasons As String() = result.Skipped.Select(Function(s) ExchangeResourceText.SkipReason(s)).ToArray()
        Assert.All(reasons, Sub(r) Assert.False(String.IsNullOrWhiteSpace(r)))
        Assert.Equal(reasons.Length, reasons.Distinct(StringComparer.Ordinal).Count())         ' five different causes, five different sentences
        Assert.Equal(Localization.T("Ничего нового не подключено. Ниже - папки и причины."), ExchangeEntryText.AttachAllLine(result))
    End Function

    <Fact>
    Public Async Function Attach_all_never_ends_in_silence() As Task
        Dim api As New ExchangeSyncTests.FakeApi()
        Dim reg As New ExchangeSyncTests.Registry()
        Dim unknown As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(Nothing, Nothing, CancellationToken.None)
        Assert.False(unknown.ListKnown)
        Dim empty As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(State({Device()}, Array.Empty(Of ExchangeResourceRecord)()), Nothing, CancellationToken.None)
        Await AttachedAsync(reg, api, AccessJson())
        Dim again As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(State({Device()}, {Folder(json:=AccessJson())}), Nothing, CancellationToken.None)
        Assert.Equal(1, again.AlreadyAttached)
        Assert.Empty(again.Skipped)
        Dim fresh As New ExchangeSyncTests.Registry()
        Dim first As ExchangeAttachAllResult = Await fresh.Sync(api).AttachListedAsync(State({Device()}, {Folder(json:=AccessJson())}), Nothing, CancellationToken.None)
        Assert.Equal(1, first.Attached)
        Dim lines As String() = {unknown, empty, again, first}.Select(Function(r) ExchangeEntryText.AttachAllLine(r)).ToArray()
        Assert.All(lines, Sub(l) Assert.False(String.IsNullOrWhiteSpace(l)))
        Assert.Equal(lines.Length, lines.Distinct(StringComparer.Ordinal).Count())
    End Function

    <Fact>
    Public Async Function Attaching_only_the_new_ones_looks_at_nothing_else() As Task
        Dim api As New ExchangeSyncTests.FakeApi()
        api.Access(Rid) = Answer(AccessJson())
        Dim reg As New ExchangeSyncTests.Registry()
        Dim listed As ExchangeDevicesState = State({Device()}, {Folder(json:=AccessJson()), Folder(Rid2, "Music")})
        Dim result As ExchangeAttachAllResult = Await reg.Sync(api).AttachListedAsync(listed, New HashSet(Of String)({Rid}), CancellationToken.None)
        Assert.Equal(1, result.Attached)
        Assert.Empty(result.Skipped)
        Assert.Equal({Rid}, api.AccessAsked.ToArray())
    End Function

End Class
#End If
