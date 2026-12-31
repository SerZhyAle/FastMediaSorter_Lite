Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit
Imports Xunit

''' <summary>
''' Unit coverage for readable consent wording, protected-folder refusals before prompting,
''' single-confirmation share-add execution, per-folder publication isolation, and visibility answers.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class RemoteShareAddTests

    Private NotInheritable Class FakeShareAddHost
        Implements IRemoteCommandHost
        Implements IRemoteShareAddHost

        Public ShareAddCalls As Integer
        Public ExecuteCalls As Integer
        Public LastFolder As String = String.Empty
        Public LastPublishThisFolder As Boolean
        Public NextResponse As AppCommandResponse

        Public Function ExecuteAsync(request As AppCommandRequest, parsed As AppParsedCommand) As Task(Of AppCommandResponse) Implements IRemoteCommandHost.ExecuteAsync
            ExecuteCalls += 1
            Return Task.FromResult(AppCommandsProtocol.DoneResponse(request.RequestId, "ok"))
        End Function

        Public Function ExecuteShareAddAsync(request As AppCommandRequest, folder As String, publishThisFolder As Boolean,
                                             ct As CancellationToken) As Task(Of AppCommandResponse) Implements IRemoteShareAddHost.ExecuteShareAddAsync
            ShareAddCalls += 1
            LastFolder = folder
            LastPublishThisFolder = publishThisFolder
            If NextResponse IsNot Nothing Then Return Task.FromResult(NextResponse)
            Return Task.FromResult(RemoteShareAdd.BuildAnswer(request.RequestId, folder, True, True, publishThisFolder, publishThisFolder,
                                                              ExchangePublishBlock.None, ExchangeAgentState.Online, Nothing))
        End Function

        Public Function IsElevated() As Boolean Implements IRemoteCommandHost.IsElevated
            Return False
        End Function

        Public Sub PostToUi(action As Action) Implements IRemoteCommandHost.PostToUi
            action.Invoke()
        End Sub

        Public Sub ScheduleQuit() Implements IRemoteCommandHost.ScheduleQuit
        End Sub
    End Class

    Private NotInheritable Class RecordingOutcomePrompt
        Implements IRemoteControlConsentPrompt
        Implements IRemoteControlConsentOutcomePrompt

        Public Calls As Integer
        Public Outcome As RemoteControlConsentOutcome = RemoteControlConsentOutcome.Declined
        Public LastRequest As RemoteControlConsentRequest

        Public Async Function AskAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of Boolean) Implements IRemoteControlConsentPrompt.AskAsync
            Return (Await AskOutcomeAsync(request, ct)) <> RemoteControlConsentOutcome.Declined
        End Function

        Public Function AskOutcomeAsync(request As RemoteControlConsentRequest, ct As CancellationToken) As Task(Of RemoteControlConsentOutcome) Implements IRemoteControlConsentOutcomePrompt.AskOutcomeAsync
            Calls += 1
            LastRequest = request
            Return Task.FromResult(Outcome)
        End Function
    End Class

    Private Shared Function WithLanguage(code As String, run As Action) As Boolean
        Dim previous As String = Localization.CurrentCode
        Localization.CurrentCode = code
        Try
            run.Invoke()
        Finally
            Localization.CurrentCode = previous
        End Try
        Return True
    End Function

    Private Shared Sub AssertNoJsonSyntax(text As String)
        Assert.DoesNotContain("{", text)
        Assert.DoesNotContain("}", text)
        Assert.DoesNotContain("""", text)
    End Sub

    Private Shared Function TestProtection() As ProtectedFolders
        Return New ProtectedFolders(
            New String() {"C:\Windows", "C:\Windows\System32", "C:\Program Files", "C:\Program Files (x86)", "C:\Program Files\Common Files"},
            New String() {"C:\", "C:\Users", "C:\Users\Alex"})
    End Function

    Private Shared Sub GrantDeviceConfirm(agent As ExchangeDeviceAgent, kit As RemoteCommandBindingTests.Kit)
        Assert.True(agent.UpdateCommandSettings(
            Function(s As RemoteControlSettings)
                Dim ticked As RemoteControlSettings = s.TickController(
                    ExchangeDeviceAgent.CommandEntryId, RemoteCommandBindingTests.Kit.ControllerId, kit.ControllerKey.Kem, "SM-S731B")
                Dim grant As RemoteControlGrant = ticked.Controller(ExchangeDeviceAgent.CommandEntryId, RemoteCommandBindingTests.Kit.ControllerId)
                Dim verbs As List(Of RemoteControlVerbInfo) = ShareManagerRemoteTable.Catalogue.Verbs().ToList()
                grant = grant.WithVerb(verbs.First(Function(v) v.Name = "share add"), RemoteControlGrantLevel.Ask, verbs)
                Return ticked.WithController(ExchangeDeviceAgent.CommandEntryId, grant)
            End Function))
    End Sub

    ' ---------------------------------------------------------------- ComposeWords

    <Fact>
    Public Sub ComposeWords_formats_share_add_remove_notify_and_schedule_add_without_json_syntax()
        WithLanguage("en", Sub()
                               Dim cases As (Verb As String, Args As String, ExpectedText As String)() = {
                                   ("share add", "{""folder"":""D:\\ExchangeLab\\share\\LAB Pictures""}", "D:\ExchangeLab\share\LAB Pictures"),
                                   ("share remove", "{""target"":""LAB Pictures""}", "LAB Pictures"),
                                   ("device notify", "{""title"":""Ping"",""text"":""Check PC"",""sound"":true}", "Check PC"),
                                   ("schedule add", "{""name"":""Backup"",""action"":""copy"",""source"":""D:\\Src"",""destination"":""E:\\Dst"",""daily"":""03:00""}", "E:\Dst")
                               }
                               For Each item In cases
                                   Dim req As New RemoteControlConsentRequest(
                                       ExchangeDeviceAgent.CommandEntryId, "dev-1", "Galaxy S25", item.Verb, item.Args,
                                       RemoteControlRisk.LeavesMachine, RemoteControlConfirm.Device)
                                   Dim words As ExternalControlPendingRequest = RemoteConsentPrompt.ComposeWords(req, ProductNames.ShareManager)
                                   Dim full As String = RemoteConsentPrompt.Compose(req, ProductNames.ShareManager)
                                   AssertNoJsonSyntax(words.Title)
                                   AssertNoJsonSyntax(words.Detail)
                                   AssertNoJsonSyntax(words.Kind)
                                   AssertNoJsonSyntax(full)
                                   Assert.Contains("Galaxy S25", words.Title)
                                   Assert.Contains(item.ExpectedText, words.Detail)
                               Next
                           End Sub)
    End Sub

    <Fact>
    Public Sub ComposeWords_for_share_add_explains_write_access_and_publishing_state()
        WithLanguage("ru", Sub()
                               Dim req As New RemoteControlConsentRequest(
                                   ExchangeDeviceAgent.CommandEntryId, "dev-1", "SM-S731B", "share add",
                                   "{""folder"":""D:\\ExchangeLab\\share\\LAB Pictures""}",
                                   RemoteControlRisk.LeavesMachine, RemoteControlConfirm.Device)

                               Dim pubOff As New RemoteShareConsentContext With {
                                   .Writable = True, .AccountConfigured = True, .PublishAllOn = False, .AlreadyPublished = False}
                               Dim wOff As ExternalControlPendingRequest = RemoteConsentPrompt.ComposeWords(req, ProductNames.ShareManager, pubOff)
                               Assert.Contains("D:\ExchangeLab\share\LAB Pictures", wOff.Detail)
                               Assert.Contains("изменять файлы", wOff.Detail)
                               Assert.Contains("Публикация в учётной записи обмена выключена", wOff.Detail)
                               Assert.Equal("Разрешить и опубликовать", wOff.AllowLabel)

                               Dim readOnlyPubOn As New RemoteShareConsentContext With {
                                   .Writable = False, .AccountConfigured = True, .PublishAllOn = True, .AlreadyPublished = False}
                               Dim wOn As ExternalControlPendingRequest = RemoteConsentPrompt.ComposeWords(req, ProductNames.ShareManager, readOnlyPubOn)
                               Assert.Contains("только просмотр", wOn.Detail)
                               Assert.Contains("будет опубликована", wOn.Detail)
                               Assert.Equal(String.Empty, wOn.AllowLabel)
                           End Sub)

        WithLanguage("en", Sub()
                               Dim req As New RemoteControlConsentRequest(
                                   ExchangeDeviceAgent.CommandEntryId, "dev-1", "SM-S731B", "share add",
                                   "{""folder"":""D:\\ExchangeLab\\share\\LAB Pictures""}",
                                   RemoteControlRisk.LeavesMachine, RemoteControlConfirm.Device)
                               Dim pubOff As New RemoteShareConsentContext With {
                                   .Writable = True, .AccountConfigured = True, .PublishAllOn = False, .AlreadyPublished = False}
                               Dim wOff As ExternalControlPendingRequest = RemoteConsentPrompt.ComposeWords(req, ProductNames.ShareManager, pubOff)
                               Assert.Contains("modify files", wOff.Detail)
                               Assert.Contains("Publishing to your exchange account is off", wOff.Detail)
                               Assert.Equal("Allow and publish", wOff.AllowLabel)
                           End Sub)
    End Sub

    ' ---------------------------------------------------------------- protected folders

    <Theory>
    <InlineData("C:\Windows")>
    <InlineData("C:\Windows\System32")>
    <InlineData("C:\Program Files")>
    <InlineData("C:\Program Files (x86)")>
    <InlineData("C:\")>
    <InlineData("C:\Users\Alex")>
    Public Async Function Protected_folders_are_refused_before_any_confirmation_prompt_opens(folder As String) As Task
        Dim host As New FakeShareAddHost()
        Dim prompt As New RecordingOutcomePrompt() With {.Outcome = RemoteControlConsentOutcome.Allow}
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New RemoteCommandBindingTests.Kit()
            rig.Ports.CommandRunner = New RemoteCommandRunner(Function() host, protection:=TestProtection())
            rig.Ports.CommandPrompt = prompt
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                GrantDeviceConfirm(agent, kit)
                Dim args As String = "{""folder"":" & System.Text.Json.JsonSerializer.Serialize(folder) & "}"
                Await agent.HandleCommandRequestAsync(kit, kit.Frame(RemoteCommandBindingTests.Kit.Json("share add", args), "req-prot"), CancellationToken.None)
                Dim answer As RemoteControlAnswer = kit.AnswerOf("req-prot")
                Assert.Equal(RemoteControlStatus.Refused, answer.Status)
                Assert.Equal(10, answer.ExitCode)
                Assert.Equal("bad-argument", answer.Reason)
                Assert.Equal(RemoteShareAdd.ProtectedFolderMessage, answer.Message)
                Assert.Equal(0, prompt.Calls)
                Assert.Equal(0, host.ShareAddCalls)
                Assert.Equal(0, host.ExecuteCalls)
            End Using
        End Using
    End Function

    ' ---------------------------------------------------------------- single confirmation & no always grant

    <Fact>
    Public Async Function Ordinary_folder_reaches_one_confirmation_and_executes_once_on_allow_and_publish() As Task
        Dim host As New FakeShareAddHost()
        Dim prompt As New RecordingOutcomePrompt() With {.Outcome = RemoteControlConsentOutcome.AllowAndPublish}
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New RemoteCommandBindingTests.Kit()
            rig.Ports.CommandRunner = New RemoteCommandRunner(Function() host, protection:=TestProtection())
            rig.Ports.CommandPrompt = prompt
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                GrantDeviceConfirm(agent, kit)
                Dim args As String = "{""folder"":""D:\\ExchangeLab\\share\\LAB Pictures""}"
                Await agent.HandleCommandRequestAsync(kit, kit.Frame(RemoteCommandBindingTests.Kit.Json("share add", args), "req-ok-1"), CancellationToken.None)
                Dim answer As RemoteControlAnswer = kit.AnswerOf("req-ok-1")
                Assert.Equal(RemoteControlStatus.Done, answer.Status)
                Assert.Equal(1, prompt.Calls)
                Assert.Equal(1, host.ShareAddCalls)
                Assert.Equal(0, host.ExecuteCalls)
                Assert.Equal("D:\ExchangeLab\share\LAB Pictures", host.LastFolder)
                Assert.True(host.LastPublishThisFolder)
            End Using
        End Using
    End Function

    <Fact>
    Public Async Function Declined_share_add_creates_no_share_and_share_add_never_allows_always_grant() As Task
        Dim info As RemoteControlVerbInfo = ShareManagerRemoteTable.Catalogue.TryGet("share add")
        Assert.NotNull(info)
        Assert.Equal(RemoteControlConfirm.Device, info.Confirm)
        Assert.Equal(RemoteControlGrantLevel.Ask, RemoteControlGrantLevels.ClampFor(info.Confirm, RemoteControlGrantLevel.Always))

        Dim host As New FakeShareAddHost()
        Dim prompt As New RecordingOutcomePrompt() With {.Outcome = RemoteControlConsentOutcome.Declined}
        Using rig As New ExchangeDeviceAgentTests.Rig(), kit As New RemoteCommandBindingTests.Kit()
            rig.Ports.CommandRunner = New RemoteCommandRunner(Function() host, protection:=TestProtection())
            rig.Ports.CommandPrompt = prompt
            rig.Ports.CommandSwitch = New ExchangeMemoryCommandSwitch(True)
            Using agent As ExchangeDeviceAgent = rig.NewAgent()
                GrantDeviceConfirm(agent, kit)
                Dim args As String = "{""folder"":""C:\\Users\\Alex\\Pictures""}"
                Await agent.HandleCommandRequestAsync(kit, kit.Frame(RemoteCommandBindingTests.Kit.Json("share add", args), "req-dec-1"), CancellationToken.None)
                Dim answer As RemoteControlAnswer = kit.AnswerOf("req-dec-1")
                Assert.Equal(RemoteControlStatus.Refused, answer.Status)
                Assert.Equal("declined", answer.Reason)
                Assert.Equal(1, prompt.Calls)
                Assert.Equal(0, host.ShareAddCalls)
                Assert.Equal(0, host.ExecuteCalls)
            End Using
        End Using
    End Function

    ' ---------------------------------------------------------------- per-folder publication isolation

    <Fact>
    Public Sub Explicit_published_folders_stay_dormant_until_added_and_leave_global_publish_off()
        Dim port As New ExchangeDeviceAgentTests.MemoryPort()
        Dim settings As New ExchangePublishSettings(port)
        Assert.Empty(settings.PublishedFolders())
        settings.RemovePublishedFolder("D:\Share\Requested")
        Assert.Equal(0, port.Writes)

        settings.AddPublishedFolder("D:\Share\Requested\")
        Assert.False(settings.PublishShares())
        Assert.True(settings.IsFolderPublished("D:\Share\Requested"))
        Assert.False(settings.IsFolderPublished("D:\Share\OtherPrivate"))
        Assert.Equal(New String() {"D:\Share\Requested"}, settings.PublishedFolders().ToArray())

        settings.RemovePublishedFolder("D:\Share\Requested")
        Assert.Empty(settings.PublishedFolders())
        Assert.False(port.Values.ContainsKey(ExchangePublishSettings.PublishedFoldersName))

        settings.AddPublishedFolder("D:\Share\One")
        settings.SetPublishShares(True)
        settings.Reset()
        Assert.False(settings.PublishShares())
        Assert.Empty(settings.PublishedFolders())
        Assert.Empty(port.Values)
    End Sub

    <Fact>
    Public Sub Plan_with_global_publish_off_publishes_only_explicitly_approved_folder()
        Dim worker As New WorkerStatus With {
            .Running = True,
            .ListenPort = 2222,
            .Username = "fms",
            .Password = "Zk7PmQ2wXr9TzS4vGnHb3JdL",
            .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50"},
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "OtherPrivate", .hostPath = "D:\Share\OtherPrivate"},
                New ShareFolder With {.name = "Requested", .hostPath = "D:\Share\Requested"}
            }
        }
        Dim inputs As New ExchangePublishInputs With {
            .Publish = False,
            .PublishedFolders = New String() {"D:\Share\Requested"},
            .Status = worker,
            .DeviceId = "AAECAwQFBgcICQoLDA0ODw",
            .PublicEndpoint = "203.0.113.5:22022"
        }
        Dim plan As ExchangePublishPlan = ExchangePublishPlan.Build(inputs)
        Assert.Equal(ExchangePublishBlock.None, plan.Block)
        Assert.Single(plan.Shares)
        Assert.Equal("Requested", plan.Shares(0).Name)
    End Sub

    ' ---------------------------------------------------------------- visibility answers

    Private Shared Function BuildLegacyAnswer(requestId As String, folder As String, addedToShare As Boolean, serverRunning As Boolean,
                                              publishThisFolder As Boolean, published As Boolean, block As ExchangePublishBlock,
                                              agentState As ExchangeAgentState, row As ExchangePublishRow) As AppCommandResponse
        Return RemoteShareAdd.BuildAnswer(requestId, folder, addedToShare, serverRunning,
                                                                              publishThisFolder, published, block, agentState, row)
    End Function

    <Fact>
    Public Sub BuildAnswer_reports_resulting_visibility_and_explanation()
        WithLanguage("en", Sub()
                               Dim published As AppCommandResponse = BuildLegacyAnswer(
                                   "r1", "D:\Share\Pic", True, True, True, True,
                                   ExchangePublishBlock.None, ExchangeAgentState.Online, Nothing)
                               Assert.Equal("published", AppCommandsProtocol.GetString(published.Data, "visibility"))
                               Assert.True(AppCommandsProtocol.GetBool(published.Data, "published", False))
                               Assert.Contains("published to your exchange account", AppCommandsProtocol.GetRemoteMessage(published))

                               Dim localOnly As AppCommandResponse = BuildLegacyAnswer(
                                   "r2", "D:\Share\Pic", True, True, False, False,
                                   ExchangePublishBlock.Off, ExchangeAgentState.Online, Nothing)
                               Assert.Equal("local-only", AppCommandsProtocol.GetString(localOnly.Data, "visibility"))
                               Assert.False(AppCommandsProtocol.GetBool(localOnly.Data, "published", True))
                               Assert.Contains("publishing is turned off", AppCommandsProtocol.GetRemoteMessage(localOnly))

                               Dim pending As AppCommandResponse = BuildLegacyAnswer(
                                   "r3", "D:\Share\Pic", False, True, True, False,
                                   ExchangePublishBlock.None, ExchangeAgentState.Stopped, Nothing)
                               Assert.Equal("publish-pending", AppCommandsProtocol.GetString(pending.Data, "visibility"))
                               Assert.Contains("read-only", AppCommandsProtocol.GetRemoteMessage(pending))
                               Assert.Contains("offline", AppCommandsProtocol.GetRemoteMessage(pending))
                           End Sub)
    End Sub

End Class
