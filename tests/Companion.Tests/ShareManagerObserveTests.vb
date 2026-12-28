Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit

''' <summary>
''' The three observe verbs of the Share Manager (ticket L0319, APP-COMMANDS 0.1 rules 1, 9, 12, 13): <c>share list</c>,
''' <c>schedule list</c> and <c>exchange status</c>. Each answer is built by a pure function, so these facts call the builder
''' directly with the program's own source objects - the worker's <c>WorkerStatus</c>/<c>ShareFolder</c>, a real
''' <c>ScheduledStore</c> over a temporary folder, a directly constructed <c>ExchangeDeviceStatus</c> and the folder queue -
''' and fix (1) the member names of every answer, (2) that nothing secret-shaped planted in the source reaches the text,
''' (3) the closed tokens and (4) the manifest the tokens are documented in. No window, no worker, no registry, no second
''' process: the round trips against a real worker, a real operation and an exchange account are a hand check of the release.
''' </summary>
Public Class ShareManagerObserveTests

    ' Values that look like what must never leave: planted in the source objects, searched for in the answer.
    Private Const Pin As String = "493817"
    Private Const Marker As String = "zz-secret-marker"

    Private Shared ReadOnly FixedZone As TimeZoneInfo = TimeZoneInfo.CreateCustomTimeZone("fms-observe-test", TimeSpan.FromHours(2), "fms-observe-test", "fms-observe-test")

    Private Shared Function Names(o As JsonObject) As String()
        Dim list As New List(Of String)()
        For Each pair As KeyValuePair(Of String, Object) In o
            list.Add(pair.Key)
        Next
        Return list.ToArray()
    End Function

    Private Shared Function EntriesOf(data As JsonObject, member As String) As List(Of JsonObject)
        Dim value As Object = Nothing
        Assert.True(data.TryGet(member, value), "member missing: " & member)
        Dim items As List(Of Object) = Assert.IsType(Of List(Of Object))(value)
        Dim result As New List(Of JsonObject)()
        For Each item As Object In items
            result.Add(Assert.IsType(Of JsonObject)(item))
        Next
        Return result
    End Function

    Private Shared Function TextOf(data As JsonObject) As String
        Return CommandJson.ToLine(data)
    End Function

    Private Shared Sub AssertNoneOf(text As String, ParamArray forbidden As String())
        For Each piece As String In forbidden
            Assert.DoesNotContain(piece, text, StringComparison.OrdinalIgnoreCase)
        Next
    End Sub

    Private Shared Function ReturnOf(verb As String, member As String) As CommandReturn
        For Each r As CommandReturn In ShareManagerCommandTable.Build().Find(verb).Returns
            If String.Equals(r.Name, member, StringComparison.Ordinal) Then Return r
        Next
        Return Nothing
    End Function

    ' --- share list ---------------------------------------------------------------------------------------

    <Fact>
    Public Sub Share_list_has_fixed_members_and_each_entry_has_exactly_folder_state_and_writable()
        Dim roots As New List(Of ShareFolder) From {
            New ShareFolder With {.name = "Photos-" & Marker, .hostPath = "D:\Photos", .accessPin = Pin, .pinProtected = True, .[readOnly] = False},
            New ShareFolder With {.name = "Docs", .hostPath = "D:\Docs", .[readOnly] = True}}
        Dim data As JsonObject = ShareManagerObserve.ShareListData(roots, True)

        Assert.Equal(New String() {"shares", "lastStartErrorKind", "lastStartErrorPort", "lastStartError"}, Names(data))
        Dim rows As List(Of JsonObject) = EntriesOf(data, "shares")
        Assert.Equal(2, rows.Count)
        For Each row As JsonObject In rows
            Assert.Equal(New String() {"folder", "state", "writable"}, Names(row))
        Next
        Assert.Equal("D:\Photos", rows(0).GetString("folder"))
        Assert.True(rows(0).GetBool("writable", False))
        Assert.Equal("D:\Docs", rows(1).GetString("folder"))
        Assert.False(rows(1).GetBool("writable", True))
    End Sub

    <Fact>
    Public Sub Share_list_carries_no_pin_name_or_other_member_of_the_worker_record()
        Dim roots As New List(Of ShareFolder) From {
            New ShareFolder With {.name = "Photos-" & Marker, .hostPath = "D:\Photos", .accessPin = Pin, .pinProtected = True, .owner = "fms"}}
        Dim text As String = TextOf(ShareManagerObserve.ShareListData(roots, True))
        AssertNoneOf(text, Pin, Marker, "pin", "password", "token", "fingerprint", "owner", "name")
    End Sub

    <Fact>
    Public Sub Share_list_state_says_whether_the_server_serves_now()
        Dim roots As New List(Of ShareFolder) From {New ShareFolder With {.hostPath = "D:\Photos"}}
        Assert.Equal("serving", EntriesOf(ShareManagerObserve.ShareListData(roots, True), "shares")(0).GetString("state"))
        Assert.Equal("stopped", EntriesOf(ShareManagerObserve.ShareListData(roots, False), "shares")(0).GetString("state"))
        Assert.Equal(ShareManagerCommandTable.ShareServing, "serving")
        Assert.Equal(ShareManagerCommandTable.ShareStopped, "stopped")
    End Sub

    <Fact>
    Public Sub Share_list_keeps_only_the_folders_this_program_owns_and_that_have_a_path()
        Dim roots As New List(Of ShareFolder) From {
            New ShareFolder With {.hostPath = "D:\Mine", .owner = Nothing},
            New ShareFolder With {.hostPath = "D:\AlsoMine", .owner = "fms"},
            New ShareFolder With {.hostPath = "D:\Disk", .owner = "filedo"},
            New ShareFolder With {.hostPath = "", .owner = "fms"},
            Nothing}
        Dim rows As List(Of JsonObject) = EntriesOf(ShareManagerObserve.ShareListData(roots, True), "shares")
        Assert.Equal(2, rows.Count)
        Assert.Equal("D:\Mine", rows(0).GetString("folder"))
        Assert.Equal("D:\AlsoMine", rows(1).GetString("folder"))
    End Sub

    <Fact>
    Public Sub Share_list_of_no_roots_is_an_empty_array_not_a_missing_member()
        Dim data As JsonObject = ShareManagerObserve.ShareListData(Nothing, False)
        Assert.Equal(New String() {"shares", "lastStartErrorKind", "lastStartErrorPort", "lastStartError"}, Names(data))
        Assert.Empty(EntriesOf(data, "shares"))
        Assert.Equal("{""shares"":[],""lastStartErrorKind"":"""",""lastStartErrorPort"":0,""lastStartError"":""""}", TextOf(data))
    End Sub

    ' --- why sharing is down, disk list (FMSWIN-1158) ------------------------------------------------------

    <Fact>
    Public Sub A_refused_start_is_reported_with_its_kind_port_and_text()
        Dim status As New WorkerStatus With {.Running = False, .DesiredPort = 61423,
            .LastStartError = "port 61423 unavailable" & ShareController.ExcludedRangeMarker & ": bind: denied"}
        Dim failure = ShareManagerObserve.StartFailureOf(status)
        Assert.Equal("excluded-range", failure.Kind)
        Assert.Equal(61423, failure.Port)
        Assert.Equal(status.LastStartError, failure.Text)
        Dim data As JsonObject = ShareManagerObserve.ShareListData(Nothing, False, failure)
        Assert.Equal("excluded-range", data.GetString("lastStartErrorKind"))
        Assert.Equal(status.LastStartError, data.GetString("lastStartError"))
    End Sub

    <Fact>
    Public Sub A_running_server_and_a_missing_status_report_no_start_failure()
        For Each status As WorkerStatus In New WorkerStatus() {Nothing,
                New WorkerStatus With {.Running = True, .DesiredPort = 2222, .LastStartError = "old"},
                New WorkerStatus With {.Running = False, .DesiredPort = 2222}}
            Dim failure = ShareManagerObserve.StartFailureOf(status)
            Assert.Equal("", failure.Kind)
            Assert.Equal(0, failure.Port)
            Assert.Equal("", failure.Text)
        Next
    End Sub

    <Fact>
    Public Sub Disk_list_carries_the_reason_and_no_id_or_key_flag()
        Dim disks As New List(Of SharedDisk) From {
            New SharedDisk With {.ContainerId = Marker, .ContainerPath = "D:\v.fdd", .RootName = "v", .State = "open",
                                 .Holder = "service", .HasStoredKey = True, .ErrorMessage = "a" & ControlChars.Lf & "b"}}
        Dim data As JsonObject = ShareManagerObserve.DiskListData(True, "", disks)
        Assert.Equal(New String() {"available", "reason", "disks"}, Names(data))
        Dim row As JsonObject = EntriesOf(data, "disks")(0)
        Assert.Equal(New String() {"path", "name", "state", "holder", "readOnly", "autostart", "error"}, Names(row))
        Assert.Equal("a b", row.GetString("error"))
        AssertNoneOf(TextOf(data), Marker, "containerId", "hasStoredKey", "password")
        Assert.Equal("not here", ShareManagerObserve.DiskRefusalReason(New WorkerStatus With {.DiskSharingError = "not here"}))
        Assert.Equal(ShareManagerObserve.DiskReasonNotOffered, ShareManagerObserve.DiskRefusalReason(New WorkerStatus()))
    End Sub

    <Fact>
    Public Sub Worker_expected_asleep_only_when_nothing_expects_it_to_run()
        Assert.True(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=False, serviceHost:=False,
                                                             workerEverStarted:=False, workerAnsweredInSession:=False,
                                                             hasPersistedWork:=False, hasRefusalOrProblem:=False))
        Assert.True(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=False, serviceHost:=True,
                                                             workerEverStarted:=True, workerAnsweredInSession:=True,
                                                             hasPersistedWork:=True, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=False, serviceHost:=False,
                                                              workerEverStarted:=False, workerAnsweredInSession:=False,
                                                              hasPersistedWork:=False, hasRefusalOrProblem:=True))
        Assert.True(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=False,
                                                             workerEverStarted:=False, workerAnsweredInSession:=False,
                                                             hasPersistedWork:=False, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=True,
                                                              workerEverStarted:=False, workerAnsweredInSession:=False,
                                                              hasPersistedWork:=False, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=False,
                                                              workerEverStarted:=True, workerAnsweredInSession:=False,
                                                              hasPersistedWork:=False, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=False,
                                                              workerEverStarted:=False, workerAnsweredInSession:=True,
                                                              hasPersistedWork:=False, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=False,
                                                              workerEverStarted:=False, workerAnsweredInSession:=False,
                                                              hasPersistedWork:=True, hasRefusalOrProblem:=False))
        Assert.False(ShareManagerObserve.WorkerExpectedAsleep(serverFeaturesEnabled:=True, serviceHost:=False,
                                                              workerEverStarted:=False, workerAnsweredInSession:=False,
                                                              hasPersistedWork:=False, hasRefusalOrProblem:=True))
    End Sub

    <Fact>
    Public Sub Persisted_worker_json_helpers_fail_closed_on_malformed_or_non_empty_state()
        Assert.False(ShareManagerObserve.HasPersistedSharesJson("[]"))
        Assert.False(ShareManagerObserve.HasPersistedSharesJson("null"))
        Assert.True(ShareManagerObserve.HasPersistedSharesJson("[{""name"":""Photos"",""hostPath"":""D:\\Photos""}]"))
        Assert.True(ShareManagerObserve.HasPersistedSharesJson(""))
        Assert.True(ShareManagerObserve.HasPersistedSharesJson("{"))
        Assert.True(ShareManagerObserve.HasPersistedSharesJson("{}"))

        Assert.False(ShareManagerObserve.HasPersistedDisksJson("{""version"":1,""disks"":[]}"))
        Assert.False(ShareManagerObserve.HasPersistedDisksJson("{""version"":1,""disks"":null}"))
        Assert.True(ShareManagerObserve.HasPersistedDisksJson("{""version"":1,""disks"":[{""rootName"":""Safe""}]}"))
        Assert.True(ShareManagerObserve.HasPersistedDisksJson("{""version"":2,""disks"":[]}"))
        Assert.True(ShareManagerObserve.HasPersistedDisksJson("{""version"":1}"))
        Assert.True(ShareManagerObserve.HasPersistedDisksJson(""))
        Assert.True(ShareManagerObserve.HasPersistedDisksJson("{bad"))

        Assert.False(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{}"))
        Assert.False(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{""port"":2222}"))
        Assert.False(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{""broadcastEnabled"":false}"))
        Assert.True(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{""broadcastEnabled"":true}"))
        Assert.True(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{""BroadcastEnabled"":true}"))
        Assert.True(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{""broadcastEnabled"":""yes""}"))
        Assert.True(ShareManagerObserve.HasPersistedBroadcastEnabledJson(""))
        Assert.True(ShareManagerObserve.HasPersistedBroadcastEnabledJson("{bad"))
    End Sub

    <Fact>
    Public Sub Has_persisted_worker_work_reads_state_dir_and_fails_closed()
        Assert.True(ShareManagerObserve.HasPersistedWorkerWork(""))
        Dim missingDir As String = Path.Combine(Path.GetTempPath(), "fms-observe-missing-" & Guid.NewGuid().ToString("N"))
        Assert.False(ShareManagerObserve.HasPersistedWorkerWork(missingDir))

        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-observe-state-" & Guid.NewGuid().ToString("N"))
        Try
            Directory.CreateDirectory(folder)
            Assert.False(ShareManagerObserve.HasPersistedWorkerWork(folder))

            File.WriteAllText(Path.Combine(folder, "shares.json"), "[]")
            File.WriteAllText(Path.Combine(folder, "diskshares.json"), "{""version"":1,""disks"":[]}")
            File.WriteAllText(Path.Combine(folder, "settings.json"), "{""port"":2222,""broadcastEnabled"":false}")
            Assert.False(ShareManagerObserve.HasPersistedWorkerWork(folder))

            File.WriteAllText(Path.Combine(folder, "shares.json"), "[{""name"":""Photos"",""hostPath"":""D:\\Photos""}]")
            Assert.True(ShareManagerObserve.HasPersistedWorkerWork(folder))

            File.WriteAllText(Path.Combine(folder, "shares.json"), "{broken")
            Assert.True(ShareManagerObserve.HasPersistedWorkerWork(folder))

            File.WriteAllText(Path.Combine(folder, "shares.json"), "[]")
            File.WriteAllText(Path.Combine(folder, "diskshares.json"), "{""version"":1,""disks"":[{""rootName"":""Safe""}]}")
            Assert.True(ShareManagerObserve.HasPersistedWorkerWork(folder))

            File.WriteAllText(Path.Combine(folder, "diskshares.json"), "{""version"":1,""disks"":[]}")
            File.WriteAllText(Path.Combine(folder, "settings.json"), "{""broadcastEnabled"":true}")
            Assert.True(ShareManagerObserve.HasPersistedWorkerWork(folder))
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    ' --- schedule list ------------------------------------------------------------------------------------

    Private Shared Function Op(id As String, name As String, action As ScheduledAction, enabled As Boolean, outcome As ScheduledRunOutcome) As ScheduledOperation
        Dim o As New ScheduledOperation With {
            .Id = id, .Name = name, .Action = action, .Enabled = enabled,
            .StartDate = New DateTime(2026, 11, 1), .AnchorMinutes = 9 * 60, .IntervalMinutes = 24 * 60,
            .HasExplicitRetryMissedRuns = True, .RetryMissedRunsAtStart = False}
        o.Source.Path = "D:\Private\Source-" & Marker
        o.Source.ResourceId = "res-id-" & Marker
        o.Source.ResourceName = "Nas-" & Marker
        o.Destination.Path = "\\nas\secret-share-" & Marker
        o.HaltDetail = "wall-secret-" & Marker
        o.Record.LastOutcome = outcome
        o.Record.LastError = "access denied for secret-error-" & Marker
        o.Record.DriveMark = "drive-mark-" & Marker
        Return o
    End Function

    <Fact>
    Public Sub Schedule_list_entry_has_expected_members_with_endpoints_and_schedule()
        Dim ops As New List(Of ScheduledOperation) From {
            Op(Guid.NewGuid().ToString("D"), "Nightly photos", ScheduledAction.Copy, True, ScheduledRunOutcome.Ok)}
        Dim data As JsonObject = ShareManagerObserve.ScheduleListData(ops, New DateTime(2026, 11, 14, 10, 0, 0), FixedZone)

        Assert.Equal(New String() {"operations"}, Names(data))
        Dim rows As List(Of JsonObject) = EntriesOf(data, "operations")
        Assert.Single(rows)
        Assert.Equal(New String() {"id", "name", "action", "source", "destination", "enabled", "startTime", "intervalMinutes", "nextRun", "lastResult"}, Names(rows(0)))
        Assert.Equal(ops(0).Id, rows(0).GetString("id"))
        Assert.Equal("Nightly photos", rows(0).GetString("name"))
        Assert.Equal("copy", rows(0).GetString("action"))
        Assert.Equal("D:\Private\Source-" & Marker, rows(0).GetString("source"))
        Assert.Equal("\\nas\secret-share-" & Marker, rows(0).GetString("destination"))
        Assert.True(rows(0).GetBool("enabled", False))
        Assert.Equal("09:00", rows(0).GetString("startTime"))
        Dim intervalValue As Object = Nothing
        Assert.True(rows(0).TryGet("intervalMinutes", intervalValue))
        Assert.Equal(1440L, Assert.IsType(Of Long)(intervalValue))
        Assert.Equal("ok", rows(0).GetString("lastResult"))
    End Sub

    <Fact>
    Public Sub Schedule_list_formats_resource_and_drive_endpoints_and_clears_destination_when_unused()
        Dim resOp As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "NAS sync", ScheduledAction.Move, False, ScheduledRunOutcome.None)
        resOp.Source.Kind = ScheduledLocationKind.Resource
        resOp.Source.Path = "photos/2026"
        resOp.AnchorMinutes = 14 * 60 + 5
        resOp.IntervalMinutes = 360

        Dim delOp As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "Cleanup", ScheduledAction.Delete, True, ScheduledRunOutcome.Ok)
        delOp.Source.Kind = ScheduledLocationKind.Drive
        delOp.Source.ResourceName = "Pixel 8"
        delOp.Source.Path = "Camera"

        Dim data As JsonObject = ShareManagerObserve.ScheduleListData(New List(Of ScheduledOperation) From {resOp, delOp}, New DateTime(2026, 11, 14, 10, 0, 0), FixedZone)
        Dim rows As List(Of JsonObject) = EntriesOf(data, "operations")
        Assert.Equal(2, rows.Count)

        Assert.Equal("Nas-" & Marker & ": photos/2026", rows(0).GetString("source"))
        Assert.Equal("\\nas\secret-share-" & Marker, rows(0).GetString("destination"))
        Assert.Equal("14:05", rows(0).GetString("startTime"))
        Dim firstInterval As Object = Nothing
        Assert.True(rows(0).TryGet("intervalMinutes", firstInterval))
        Assert.Equal(360L, Assert.IsType(Of Long)(firstInterval))
        Assert.Null(rows(0).GetString("nextRun"))

        Assert.Equal("Google Drive: Pixel 8: Camera", rows(1).GetString("source"))
        Assert.Equal("", rows(1).GetString("destination"))
    End Sub

    <Fact>
    Public Sub Schedule_list_carries_no_error_text_internal_id_or_record_secrets()
        Dim ops As New List(Of ScheduledOperation) From {
            Op(Guid.NewGuid().ToString("D"), "  Nightly photos  ", ScheduledAction.Move, True, ScheduledRunOutcome.Failed)}
        ops(0).Source.Kind = ScheduledLocationKind.Resource
        ops(0).Source.Path = "albums"
        Dim data As JsonObject = ShareManagerObserve.ScheduleListData(ops, New DateTime(2026, 11, 14, 10, 0, 0), FixedZone)
        Dim text As String = TextOf(data)
        AssertNoneOf(text, "denied", "secret-error", "wall-secret", "drive-mark", "res-id-", "password", "token", "resourceId")
        ' The name an owner gave the operation is trimmed, while endpoints and schedule come from the operation definition.
        Assert.Equal("Nightly photos", EntriesOf(data, "operations")(0).GetString("name"))
    End Sub

    <Fact>
    Public Sub Schedule_next_run_is_iso_8601_with_the_offset_and_null_when_the_scheduler_does_not_arm_it()
        Dim now As New DateTime(2026, 11, 14, 10, 0, 0)
        Dim armed As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "a", ScheduledAction.Copy, True, ScheduledRunOutcome.None)
        Assert.Equal("2026-11-15T09:00:00+02:00", ShareManagerObserve.NextRunText(armed, now, FixedZone))

        Dim off As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "b", ScheduledAction.Copy, False, ScheduledRunOutcome.None)
        Assert.Null(ShareManagerObserve.NextRunText(off, now, FixedZone))

        Dim walled As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "c", ScheduledAction.Copy, True, ScheduledRunOutcome.Wall)
        walled.Halt = ScheduledHalt.Wall
        Assert.Equal("2026-11-15T09:00:00+02:00", ShareManagerObserve.NextRunText(walled, now, FixedZone))

        Dim parked As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "d", ScheduledAction.Copy, True, ScheduledRunOutcome.None)
        parked.Halt = ScheduledHalt.InvalidDefinition
        Assert.Null(ShareManagerObserve.NextRunText(parked, now, FixedZone))

        Dim data As JsonObject = ShareManagerObserve.ScheduleListData(New List(Of ScheduledOperation) From {off}, now, FixedZone)
        Dim value As Object = "unset"
        Assert.True(EntriesOf(data, "operations")(0).TryGet("nextRun", value), "nextRun is a member even when null")
        Assert.Null(value)
    End Sub

    <Fact>
    Public Sub Every_action_and_every_last_result_has_a_documented_token_that_is_not_the_unknown_one()
        Dim actionText As String = ReturnOf("schedule list", "operations").Description
        For Each v As Object In [Enum].GetValues(GetType(ScheduledAction))
            Dim token As String = ShareManagerObserve.ActionToken(DirectCast(v, ScheduledAction))
            Assert.NotEqual(ShareManagerCommandTable.ActionUnknown, token)
            Assert.Contains(token, actionText, StringComparison.Ordinal)
        Next
        For Each v As Object In [Enum].GetValues(GetType(ScheduledRunOutcome))
            Dim token As String = ShareManagerObserve.ResultToken(DirectCast(v, ScheduledRunOutcome))
            Assert.NotEqual(ShareManagerCommandTable.ResultUnknown, token)
            Assert.Contains(token, actionText, StringComparison.Ordinal)
        Next
        ' A value this build does not know is the closed "unknown", never a number or a name.
        Assert.Equal(ShareManagerCommandTable.ActionUnknown, ShareManagerObserve.ActionToken(CType(99, ScheduledAction)))
        Assert.Equal(ShareManagerCommandTable.ResultUnknown, ShareManagerObserve.ResultToken(CType(99, ScheduledRunOutcome)))
    End Sub

    <Fact>
    Public Sub Operations_read_back_from_a_real_store_list_in_order_without_running_anything()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-observe-" & Guid.NewGuid().ToString("N"))
        Try
            Dim store As New ScheduledStore(folder)
            Dim first As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "Nightly photos", ScheduledAction.Copy, True, ScheduledRunOutcome.Ok)
            first.CreatedAt = New DateTime(2026, 11, 1, 8, 0, 0)
            Dim second As ScheduledOperation = Op(Guid.NewGuid().ToString("D"), "Old downloads", ScheduledAction.Delete, False, ScheduledRunOutcome.Failed)
            second.CreatedAt = New DateTime(2026, 11, 2, 8, 0, 0)
            store.SaveImported(first)
            store.SaveImported(second)

            Dim data As JsonObject = ShareManagerObserve.ScheduleListData(store.LoadAll(), New DateTime(2026, 11, 14, 10, 0, 0), FixedZone)
            Dim rows As List(Of JsonObject) = EntriesOf(data, "operations")
            Assert.Equal(2, rows.Count)
            Assert.Equal("Nightly photos", rows(0).GetString("name"))
            Assert.Equal("copy", rows(0).GetString("action"))
            Assert.Equal("D:\Private\Source-" & Marker, rows(0).GetString("source"))
            Assert.Equal("\\nas\secret-share-" & Marker, rows(0).GetString("destination"))
            Assert.Equal("09:00", rows(0).GetString("startTime"))
            Assert.Equal("ok", rows(0).GetString("lastResult"))
            Assert.Equal("2026-11-15T09:00:00+02:00", rows(0).GetString("nextRun"))
            Assert.Equal("Old downloads", rows(1).GetString("name"))
            Assert.Equal("delete", rows(1).GetString("action"))
            Assert.Equal("D:\Private\Source-" & Marker, rows(1).GetString("source"))
            Assert.Equal("", rows(1).GetString("destination"))
            Assert.Equal("09:00", rows(1).GetString("startTime"))
            Assert.False(rows(1).GetBool("enabled", True))
            Assert.Equal("failed", rows(1).GetString("lastResult"))
            Assert.Null(rows(1).GetString("nextRun"))
            AssertNoneOf(TextOf(data), "denied", "secret-error", "wall-secret", "drive-mark")
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    ' --- exchange status ----------------------------------------------------------------------------------

    Private Shared Function Configured(state As ExchangeAgentState, Optional server As String = "exchange.example.org:9443",
                                       Optional connectedSinceUtc As DateTimeOffset? = Nothing) As ExchangeDeviceStatus
        Return New ExchangeDeviceStatus(True, state, "bad-credentials-" & Marker, New String() {"e2e-v1"}, "device-" & Marker,
                                        "Name-" & Marker, "login-" & Marker, server,
                                        ExchangeCertificateKind.None, "fp-" & Marker, "public-" & Marker, connectedSinceUtc)
    End Function

    <Fact>
    Public Sub Exchange_status_has_legacy_and_rule_29_members_and_no_login_device_or_key()
        Dim sinceUtc As New DateTimeOffset(2026, 12, 13, 14, 2, 11, TimeSpan.Zero)
        Dim funcs As IReadOnlyList(Of String) = ShareManagerObserve.ActiveExchangeFunctions(
            commandsOn:=True, sharePublishing:=True, broadcasting:=False, casting:=False, clipboardRunning:=False, schedulesEnabled:=True)
        Dim data As JsonObject = ShareManagerObserve.ExchangeStatusData(Configured(ExchangeAgentState.Online, "exchange.example.org:9443", sinceUtc), 3, funcs)
        Assert.Equal(New String() {"accountConfigured", "state", "pendingRequests", "connected", "server", "since", "functions"}, Names(data))
        Assert.True(data.GetBool("accountConfigured", False))
        Assert.Equal("online", data.GetString("state"))
        Dim pending As Object = Nothing
        Assert.True(data.TryGet("pendingRequests", pending))
        Assert.Equal(3, Assert.IsType(Of Integer)(pending))
        Assert.True(data.GetBool("connected", False))
        Assert.Equal("exchange.example.org:9443", data.GetString("server"))
        Assert.Equal("2026-12-13T14:02:11Z", data.GetString("since"))
        Assert.Equal("commands,share,schedules", data.GetString("functions"))
        AssertNoneOf(TextOf(data), Marker, "login", "device", "fingerprint", "key", "reason", "public")
    End Sub

    <Fact>
    Public Sub Exchange_status_with_no_account_says_not_configured_and_nothing_pending()
        Dim data As JsonObject = ShareManagerObserve.ExchangeStatusData(DirectCast(Nothing, ExchangeDeviceStatus), 0)
        Assert.Equal(New String() {"accountConfigured", "state", "pendingRequests", "connected", "server", "since", "functions"}, Names(data))
        Assert.False(data.GetBool("accountConfigured", True))
        Assert.Equal("not-configured", data.GetString("state"))
        Assert.False(data.GetBool("connected", True))
        Assert.Equal("", data.GetString("server"))
        Assert.Equal("", data.GetString("since"))
        Assert.Equal("", data.GetString("functions"))
        Assert.Equal("{""accountConfigured"":false,""state"":""not-configured"",""pendingRequests"":0,""connected"":false,""server"":"""",""since"":"""",""functions"":""""}", TextOf(data))
    End Sub

    <Fact>
    Public Sub Exchange_status_connected_is_true_only_when_online_and_handles_ipv6_and_fallbacks()
        Dim localSince As New DateTimeOffset(2026, 12, 13, 16, 2, 11, TimeSpan.FromHours(2))
        For Each v As Object In [Enum].GetValues(GetType(ExchangeAgentState))
            Dim state As ExchangeAgentState = DirectCast(v, ExchangeAgentState)
            Dim data As JsonObject = ShareManagerObserve.ExchangeStatusData(Configured(state, "exchange.example.org:9443", localSince), 0, {"commands"})
            Dim expectOnline As Boolean = state = ExchangeAgentState.Online
            Assert.Equal(expectOnline, data.GetBool("connected", Not expectOnline))
            Assert.Equal("exchange.example.org:9443", data.GetString("server"))
            Assert.Equal(If(expectOnline, "2026-12-13T14:02:11Z", ""), data.GetString("since"))
            Assert.Equal("commands", data.GetString("functions"))

            Dim unconfigured As JsonObject = ShareManagerObserve.ExchangeStatusData(False, state, 0, "exchange.example.org:9443", localSince)
            Assert.False(unconfigured.GetBool("connected", True))
            Assert.Equal("", unconfigured.GetString("server"))
            Assert.Equal("", unconfigured.GetString("since"))
        Next

        Dim ipv6 As JsonObject = ShareManagerObserve.ExchangeStatusData(Configured(ExchangeAgentState.Stopped, "[2001:db8::1]:9443", Nothing), 0)
        Assert.False(ipv6.GetBool("connected", True))
        Assert.Equal("[2001:db8::1]:9443", ipv6.GetString("server"))
        Assert.Equal("", ipv6.GetString("since"))

        Dim onlineUnknownSince As JsonObject = ShareManagerObserve.ExchangeStatusData(Configured(ExchangeAgentState.Online, "invalid-server", Nothing), 0)
        Assert.True(onlineUnknownSince.GetBool("connected", False))
        Assert.Equal("", onlineUnknownSince.GetString("server"))
        Assert.Equal("", onlineUnknownSince.GetString("since"))
    End Sub

    <Fact>
    Public Sub Every_agent_state_has_a_documented_token_and_no_account_always_reads_not_configured()
        Dim stateText As String = ReturnOf("exchange status", "state").Description
        For Each v As Object In [Enum].GetValues(GetType(ExchangeAgentState))
            Dim state As ExchangeAgentState = DirectCast(v, ExchangeAgentState)
            Dim token As String = ShareManagerObserve.ExchangeStateToken(True, state)
            Assert.Contains(token, stateText, StringComparison.Ordinal)
            ' "not configured" is a fact about the account, so no state of the agent can say otherwise.
            Assert.Equal("not-configured", ShareManagerObserve.ExchangeStateToken(False, state))
        Next
        Assert.Equal("connecting", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.Connecting))
        Assert.Equal("reconnecting", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.Reconnecting))
        Assert.Equal("sign-in-again", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.SignInAgain))
        Assert.Equal("pin-mismatch", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.PinMismatch))
        Assert.Equal("update-needed", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.UpdateNeeded))
        Assert.Equal("defect", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.Defect))
        Assert.Equal("stopped", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.Stopped))
        ' An account that is on disk while no agent runs reads as stopped, never as "not configured".
        Assert.Equal("stopped", ShareManagerObserve.ExchangeStateToken(True, ExchangeAgentState.NotConfigured))
    End Sub

    <Fact>
    Public Sub Pending_requests_never_go_below_zero()
        Dim value As Object = Nothing
        Assert.True(ShareManagerObserve.ExchangeStatusData(True, ExchangeAgentState.Online, -5).TryGet("pendingRequests", value))
        Assert.Equal(0, Assert.IsType(Of Integer)(value))
    End Sub

    <Fact>
    Public Sub Outstanding_requests_count_the_queued_ones_and_the_one_on_the_screen()
        Dim queue As New FolderProposalQueue(Function() 0L)
        Assert.Equal(0, queue.OutstandingCount)
        queue.Offer("D:\A", Nothing)
        queue.Offer("D:\B", Nothing)
        Assert.Equal(2, queue.OutstandingCount)
        Assert.Equal("D:\A", queue.TakeNext())
        ' D:\A is on the screen now: no longer pending, still waiting for the person's answer.
        Assert.Equal(1, queue.PendingCount)
        Assert.Equal(2, queue.OutstandingCount)
        queue.Complete("D:\A")
        Assert.Equal(1, queue.OutstandingCount)
    End Sub

    ' --- the manifest documents what the builders write --------------------------------------------------

    <Fact>
    Public Sub The_manifest_returns_name_the_members_the_builders_write()
        Dim returns As New List(Of String)()
        For Each r As CommandReturn In ShareManagerCommandTable.Build().Find("share list").Returns
            returns.Add(r.Name)
        Next
        Assert.Equal(New String() {"shares", "lastStartErrorKind", "lastStartErrorPort", "lastStartError"}, returns.ToArray())
        Dim entry As String = ReturnOf("share list", "shares").Description
        For Each member As String In New String() {"folder", "state", "writable"}
            Assert.Contains(member, entry, StringComparison.Ordinal)
        Next

        returns.Clear()
        For Each r As CommandReturn In ShareManagerCommandTable.Build().Find("schedule list").Returns
            returns.Add(r.Name)
        Next
        Assert.Equal(New String() {"operations"}, returns.ToArray())
        Dim operationText As String = ReturnOf("schedule list", "operations").Description
        For Each member As String In New String() {"id", "name", "action", "source", "destination", "enabled", "startTime", "intervalMinutes", "nextRun", "lastResult"}
            Assert.Contains(member, operationText, StringComparison.Ordinal)
        Next

        returns.Clear()
        For Each r As CommandReturn In ShareManagerCommandTable.Build().Find("exchange status").Returns
            returns.Add(r.Name)
        Next
        Assert.Equal(New String() {"accountConfigured", "state", "pendingRequests", "connected", "server", "since", "functions"}, returns.ToArray())
    End Sub

    <Fact>
    Public Sub No_returned_member_is_named_like_a_secret()
        For Each verb As String In New String() {"share list", "disk list", "schedule list", "exchange status"}
            For Each r As CommandReturn In ShareManagerCommandTable.Build().Find(verb).Returns
                For Each bad As String In New String() {"password", "pin", "token", "secret", "key", "address", "peer", "user", "login", "fingerprint"}
                    Assert.DoesNotContain(bad, r.Name, StringComparison.OrdinalIgnoreCase)
                Next
                If Not String.Equals(verb, "exchange status", StringComparison.Ordinal) Then
                    Assert.DoesNotContain("server", r.Name, StringComparison.OrdinalIgnoreCase)
                End If
            Next
        Next
    End Sub

    ' --- the sentences -----------------------------------------------------------------------------------

    <Fact>
    Public Sub The_sentences_carry_their_values_and_leave_no_placeholder()
        Dim shared2 As String = ShareManagerCommandText.SharedFolders(2)
        Assert.Contains("2", shared2, StringComparison.Ordinal)
        Dim scheduled As String = ShareManagerCommandText.ScheduledOperations(4)
        Assert.Contains("4", scheduled, StringComparison.Ordinal)
        Dim state As String = ShareManagerCommandText.ExchangeState("online", 3)
        Assert.Contains("online", state, StringComparison.Ordinal)
        Assert.Contains("3", state, StringComparison.Ordinal)
        For Each text As String In New String() {shared2, scheduled, state, ShareManagerCommandText.WorkerSilent(), ShareManagerCommandText.ExchangeNotSetUp(),
                                                 ShareManagerCommandText.Failed()}
            Assert.False(String.IsNullOrWhiteSpace(text))
            Assert.DoesNotContain("{", text, StringComparison.Ordinal)
        Next
    End Sub

End Class
