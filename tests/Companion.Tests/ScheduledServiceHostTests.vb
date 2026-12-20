Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text.Json.Nodes
Imports System.Text.RegularExpressions
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>FMSWIN-0953: service.json, the host mode and the hand-over of SCHEDULED-OPERATIONS 0.2 rules 32-37 (design
''' CYRFLP-0259 S1-S5), with a fake service-state query and a manual clock. No real service and no SCM call.</summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledServiceHostTests

    Private NotInheritable Class FakeServiceStates
        Implements IScheduledServiceStateQuery
        Friend Property Status As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone}
        Friend Property LastName As String = ""

        Public Function Query(serviceName As String) As ScheduledServiceStatus Implements IScheduledServiceStateQuery.Query
            LastName = serviceName
            Return Status
        End Function
    End Class

    Private Shared Function NewEngine(folder As String, clock As ManualClock, mode As ScheduledHostMode, states As FakeServiceStates,
                                      Optional services As ScheduledServices = Nothing) As ScheduledEngine
        Dim selectedServices As ScheduledServices = If(services, New ScheduledServices With {.Clock = AddressOf clock.Read})
        ' Election tests do not discover or launch an installed helper.
        selectedServices.LocateFileDo = Function() ""
        Dim engine As New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder), selectedServices, New RecordingTimers())
        engine.HostMode = mode
        engine.ServiceStates = states
        engine.ComponentOn = Function() True
        engine.OriginPresent = Function(record As ScheduledServiceRecord) True
        engine.CatchUpDelay = TimeSpan.Zero
        Return engine
    End Function

    Private Shared Sub WriteServiceJson(folder As String, clock As ManualClock)
        Assert.True(ScheduledServiceRecord.Write(folder, New ScheduledServiceRecord With {
            .Product = "Test.Service", .ServiceName = "Test.ServiceScheduled_00000000", .Account = "S-1-5-21-1-2-3-1001",
            .Image = "C:\img\x.exe", .Origin = "C:\origin\x.exe", .RegisteredAt = clock.Now}))
    End Sub

    Private Shared Function HostNotice(folder As String) As JsonObject
        Using stream As New FileStream(Path.Combine(folder, "host.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Return DirectCast(JsonNode.Parse(stream), JsonObject)
        End Using
    End Function

    Private Shared Function YieldRequests(folder As String) As String()
        Dim requests As String = Path.Combine(folder, "requests")
        If Not Directory.Exists(requests) Then Return Array.Empty(Of String)()
        Return Directory.GetFiles(requests, "*.json").Where(Function(f) File.ReadAllText(f).Contains("""yield""")).ToArray()
    End Function

    Private Shared Function Codes(folder As String) As List(Of String)
        Return New ScheduledJournal(folder).ReadRecent().Select(Function(e) e.Code).ToList()
    End Function

    ' --- service.json (formats section 9, rules 3 and 32) ---------------------------------------------

    <Fact>
    Public Sub Service_json_is_written_under_the_lock_keeps_unknown_members_and_is_deleted()
        Using tree As New ScratchTree()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            WriteServiceJson(folder, clock)
            Dim file As String = Path.Combine(folder, "service.json")
            Dim root As JsonObject = DirectCast(JsonNode.Parse(IO.File.ReadAllText(file)), JsonObject)
            root("futureMember") = "kept"
            IO.File.WriteAllText(file, root.ToJsonString())
            WriteServiceJson(folder, clock)
            Assert.Contains("futureMember", IO.File.ReadAllText(file))
            Dim read As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(folder)
            Assert.NotNull(read)
            Assert.Equal("Test.ServiceScheduled_00000000", read.ServiceName)
            Assert.Equal("Test.Service", read.Product)
            Assert.Equal("C:\origin\x.exe", read.Origin)
            Assert.Equal(clock.Now, read.RegisteredAt.Value)
            Assert.True(ScheduledServiceRecord.Delete(folder))
            Assert.False(IO.File.Exists(file))
            Assert.Null(ScheduledServiceRecord.TryRead(folder))
        End Using
    End Sub

    <Fact>
    Public Sub The_service_name_is_the_product_Scheduled_and_eight_hex_digits_of_the_sid()
        Dim name As String = ScheduledServiceRecord.ServiceNameFor("SerZhyAle.CyrFlip", "S-1-5-21-1-2-3-1001")
        Assert.Matches(New Regex("^SerZhyAle\.CyrFlipScheduled_[0-9a-f]{8}$"), name)
        Assert.Equal(name, ScheduledServiceRecord.ServiceNameFor("SerZhyAle.CyrFlip", "S-1-5-21-1-2-3-1001"))
        Assert.NotEqual(name, ScheduledServiceRecord.ServiceNameFor("SerZhyAle.CyrFlip", "S-1-5-21-1-2-3-1002"))
    End Sub

    ' --- rule 33 / S1 ------------------------------------------------------------------------------------

    <Fact>
    Public Sub S1_a_program_stays_out_while_the_service_hosts_and_hosts_when_it_stops()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            WriteServiceJson(folder, clock)
            Dim states As New FakeServiceStates With {.Status = New ScheduledServiceStatus With {
                .State = ScheduledServiceRunState.Running, .ProcessId = Environment.ProcessId, .StartedAt = clock.Now.AddHours(-1)}}
            Using service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, states),
                  app As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.App, states)
                service.Start()
                Assert.True(service.IsHosting)
                Assert.Equal("service", ScheduledStoreFiles.ReadText(HostNotice(folder), "kind"))
                app.Start()
                Assert.False(app.IsHosting)
                Assert.Equal("Test.ServiceScheduled_00000000", states.LastName)
                Assert.Equal("Test.Service", app.ServiceHostProduct)
                Assert.False(app.IsWaitingForHost)
                service.Dispose()
                states.Status = New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Stopped}
                app.PollStore()
                Assert.True(app.IsHosting)
                Assert.Equal("", app.ServiceHostProduct)
                Assert.Equal("app", ScheduledStoreFiles.ReadText(HostNotice(folder), "kind"))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub S1_a_running_service_that_does_not_host_keeps_the_program_out_only_for_sixty_seconds()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            WriteServiceJson(folder, clock)
            Dim states As New FakeServiceStates With {.Status = New ScheduledServiceStatus With {
                .State = ScheduledServiceRunState.StartPending, .ProcessId = 4242}}
            Using app As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.App, states)
                app.Start()
                Assert.False(app.IsHosting)
                Assert.Equal("Test.Service", app.ServiceHostProduct)
                clock.Now = clock.Now.AddSeconds(59)
                app.PollStore()
                Assert.False(app.IsHosting)
                clock.Now = clock.Now.AddSeconds(2)
                app.PollStore()
                Assert.True(app.IsHosting)
            End Using
        End Using
    End Sub

    ' --- rule 34 / S2, S4, S5 ---------------------------------------------------------------------------

    <Fact>
    Public Sub S2_S4_a_service_sends_one_yield_per_pid_and_retries_every_second_for_ten_minutes()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            Dim states As New FakeServiceStates()
            Using app As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.App, states),
                  service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, states)
                app.Start()
                Assert.True(app.IsHosting)
                Assert.True(service.ElectionRetryDelay >= TimeSpan.FromSeconds(5))
                service.Start()
                Assert.False(service.IsHosting)
                Dim sent As String() = YieldRequests(folder)
                Assert.Single(sent)
                Dim request As JsonObject = DirectCast(JsonNode.Parse(File.ReadAllText(sent(0))), JsonObject)
                Assert.Equal(ScheduledElection.Product, ScheduledStoreFiles.ReadText(request, "requestedBy"))
                Assert.Equal(TimeSpan.FromSeconds(1), service.ElectionRetryDelay)
                service.RetryElection()
                Assert.Single(YieldRequests(folder))
                clock.Now = clock.Now.AddMinutes(10).AddSeconds(1)
                Assert.True(service.ElectionRetryDelay >= TimeSpan.FromSeconds(5))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub S5_a_service_sends_no_yield_to_a_service_and_a_service_host_refuses_one()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            Dim states As New FakeServiceStates()
            Using first As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, states),
                  second As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, states)
                first.Start()
                second.Start()
                Assert.True(first.IsHosting)
                Assert.False(second.IsHosting)
                Assert.Empty(YieldRequests(folder))
                Dim requests As String = Directory.CreateDirectory(Path.Combine(folder, "requests")).FullName
                Dim file As String = Path.Combine(requests, Guid.NewGuid().ToString("N") & ".json")
                IO.File.WriteAllText(file, "{""version"":1,""verb"":""yield"",""requestedAt"":""" &
                                     ScheduledJson.FormatTime(clock.Now) & """,""requestedBy"":""Other""}")
                first.PollStore()
                Assert.False(IO.File.Exists(file))
                Assert.True(first.IsHosting)
                Assert.False(first.IsLeaving)
                Assert.Contains("request-unsupported", Codes(folder))
                Assert.DoesNotContain(ScheduledEngine.YieldedNote, Codes(folder))
            End Using
        End Using
    End Sub

    ' --- rule 34 / S3 -----------------------------------------------------------------------------------

    <Fact>
    Public Sub S3_a_program_host_hands_over_after_its_running_run_ends_and_journals_yielded()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 2, 0, 0))
            Dim op As ScheduledOperation = ScheduledElectionTests.MakeOperation(tree, clock.Now)
            Assert.Equal(ScheduledSaveOutcome.Saved, New ScheduledStore(folder).SaveDefinition(op))
            Dim states As New FakeServiceStates()
            Dim appServices As New ScheduledServices With {.Clock = AddressOf clock.Read}
            Dim reached As New ManualResetEventSlim(False)
            Dim release As New ManualResetEventSlim(False)
            appServices.BeforeItem = Sub(relative As String)
                                         reached.Set()
                                         release.Wait(TimeSpan.FromSeconds(20))
                                     End Sub
            Using app As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.App, states, appServices),
                  service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, states)
                app.Start()
                Assert.True(app.IsHosting)
                Assert.Equal(TriggerOutcome.Started, app.RunNow(op.Id))
                Assert.True(reached.Wait(TimeSpan.FromSeconds(20)))
                service.Start()
                Assert.Single(YieldRequests(folder))
                app.PollStore()
                Assert.Empty(YieldRequests(folder))
                Assert.True(app.IsLeaving)
                Assert.True(app.IsHosting)
                service.RetryElection()
                Assert.False(service.IsHosting)
                release.Set()
                app.WhenIdleAsync().GetAwaiter().GetResult()
                Assert.False(app.IsHosting)
                Dim journal As List(Of JournalEntry) = New ScheduledJournal(folder).ReadRecent()
                Assert.Contains(journal, Function(e) e.Kind = "run" AndAlso e.Code = "ok")
                Assert.Contains(journal, Function(e) e.Kind = "note" AndAlso e.Code = ScheduledEngine.YieldedNote)
                Assert.DoesNotContain(journal, Function(e) e.Code = "cancelled")
                service.RetryElection()
                Assert.True(service.IsHosting)
                Assert.Equal("service", ScheduledStoreFiles.ReadText(HostNotice(folder), "kind"))
                ' From now on the program follows rule 33: no service.json yet, but it yielded less than 60 seconds ago.
                WriteServiceJson(folder, clock)
                states.Status = New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Running, .ProcessId = 777,
                                                                 .StartedAt = clock.Now.AddHours(-1)}
                service.Dispose()
                app.PollStore()
                Assert.False(app.IsHosting)
                clock.Now = clock.Now.AddSeconds(61)
                app.PollStore()
                Assert.True(app.IsHosting)
            End Using
        End Using
    End Sub

    ' --- rules 36 and 37 ----------------------------------------------------------------------------------

    <Fact>
    Public Sub Rule36_the_switch_off_leaves_hosting_takes_no_part_and_asks_the_service_to_stop()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            Dim switchOn As Boolean = True
            Dim raised As Integer = 0
            Using service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, New FakeServiceStates())
                service.ComponentOn = Function() switchOn
                AddHandler service.ServiceStopRequested, Sub(sender As Object, e As EventArgs) raised += 1
                service.Start()
                Assert.True(service.IsHosting)
                Assert.Equal(ScheduledServiceStopReason.None, service.ServiceStopReason)
                switchOn = False
                service.PollStore()
                Assert.False(service.IsHosting)
                Assert.Equal(ScheduledServiceStopReason.ComponentOff, service.ServiceStopReason)
                Assert.Equal(1, raised)
                switchOn = True
                service.PollStore()
                service.RetryElection()
                Assert.False(service.IsHosting)
                Assert.Equal(1, raised)
                Using handle As New FileStream(Path.Combine(folder, "host.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.Read)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Rule37_an_origin_gone_at_start_or_after_24_hours_stops_the_service_without_hosting()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            Using gone As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, New FakeServiceStates())
                gone.OriginPresent = Function(record As ScheduledServiceRecord) False
                gone.Start()
                Assert.False(gone.IsHosting)
                Assert.Equal(ScheduledServiceStopReason.OriginGone, gone.ServiceStopReason)
            End Using
            Dim present As Boolean = True
            Dim checks As Integer = 0
            Using service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, New FakeServiceStates())
                service.OriginPresent = Function(record As ScheduledServiceRecord)
                                            checks += 1
                                            Return present
                                        End Function
                service.Start()
                Assert.True(service.IsHosting)
                Assert.Equal(1, checks)
                present = False
                clock.Now = clock.Now.AddHours(23)
                service.PollStore()
                Assert.Equal(1, checks)
                Assert.True(service.IsHosting)
                clock.Now = clock.Now.AddHours(1)
                service.PollStore()
                Assert.Equal(2, checks)
                Assert.False(service.IsHosting)
                Assert.Equal(ScheduledServiceStopReason.OriginGone, service.ServiceStopReason)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Rule37_the_orderly_stop_closes_host_json_and_takes_no_part_afterwards()
        Using tree As New ScratchTree(), hive As New ScratchHive()
            Dim folder As String = tree.Dir("state")
            Dim clock As New ManualClock(New DateTime(2026, 12, 18, 10, 0, 0))
            Using service As ScheduledEngine = NewEngine(folder, clock, ScheduledHostMode.Service, New FakeServiceStates())
                service.Start()
                Assert.True(service.IsHosting)
                service.StopOrderlyAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult()
                Assert.False(service.IsHosting)
                Using handle As New FileStream(Path.Combine(folder, "host.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.Read)
                End Using
            End Using
        End Using
    End Sub
End Class
