Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.AppCommandsKit
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' FMSWIN-1512 (REMOTE-CONTROL 0.38 rule 38, DEVICE-EXCHANGE 1.54 item JU, APP-COMMANDS 0.17 item AQ):
''' cross-TFM tests (net48 and net10.0-windows) for manifest array metadata, peer-copy reason tokens,
''' offered-manifest parsing, strict request validation, controller fallback/push-retry/pagination,
''' host-key-mismatch hard refusal, and verified-only Move deletion helper.
''' </summary>
Public Class RemoteControlPeerCopyCoreTests

    Private Shared ReadOnly Now0 As New DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero)

    Private NotInheritable Class QueueCarrier
        Implements IRemoteCommandCarrier

        Private ReadOnly _handler As Func(Of RemoteControlTargetDevice, String, Byte(), RemoteControlCarrierReply)
        Public ReadOnly Calls As New List(Of Tuple(Of String, String, String))()

        Public Sub New(handler As Func(Of RemoteControlTargetDevice, String, Byte(), RemoteControlCarrierReply))
            _handler = handler
        End Sub

        Public Function AskAsync(target As RemoteControlTargetDevice, requestId As String, clear As Byte(), ttlSeconds As Integer,
                                 ct As CancellationToken) As Task(Of RemoteControlCarrierReply) Implements IRemoteCommandCarrier.AskAsync
            Dim json As String = Encoding.UTF8.GetString(clear)
            Calls.Add(Tuple.Create(target.DeviceId, requestId, json))
            Return Task.FromResult(_handler.Invoke(target, requestId, clear))
        End Function
    End Class

    Private Shared Function Target(deviceId As String, Optional name As String = "Device", Optional kem As String = "KEM-1") As RemoteControlTargetDevice
        Return New RemoteControlTargetDevice(deviceId, name, "fms-share-manager", RemoteControlTransportKind.Server, True, "", kem)
    End Function

    <Fact>
    Public Sub CommandArg_emits_items_object_only_for_array_with_item_kind()
        Dim arrArg As New AppManifestArg With {.Name = "items", .Kind = AppArgumentKind.Array, .Required = True, .Description = "Names"}
        AppCommandsProtocol.SetArrayItemsKind(arrArg, AppArgumentKind.String)
        Dim arrCmd As New AppManifestCommand With {.Name = "test"}
        arrCmd.Args.Add(arrArg)
        Dim arrManifest As New AppCommandManifest()
        arrManifest.Commands.Add(arrCmd)
        Dim json As String = AppCommandsProtocol.ToJsonLine(
            arrManifest.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0).Find("args").Items(0))
        Assert.Contains("""kind"":""array"",""items"":{""kind"":""string""}", json)

        arrArg.Title = "Files"
        Dim withTitleJson As String = AppCommandsProtocol.ToJsonLine(
            arrManifest.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0).Find("args").Items(0))
        Assert.Contains("""items"":{""kind"":""string""}", withTitleJson)
        Assert.Contains("""title"":""Files""", withTitleJson)

        Dim scalarArg As New AppManifestArg With {.Name = "job-id", .Kind = AppArgumentKind.String, .Required = True, .Description = "Job"}
        AppCommandsProtocol.SetArrayItemsKind(scalarArg, AppArgumentKind.String)
        Dim scalarCmd As New AppManifestCommand With {.Name = "test"}
        scalarCmd.Args.Add(scalarArg)
        Dim scalarManifest As New AppCommandManifest()
        scalarManifest.Commands.Add(scalarCmd)
        Dim scalarJson As String = AppCommandsProtocol.ToJsonLine(
            scalarManifest.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0).Find("args").Items(0))
        Assert.DoesNotContain("""items"":", scalarJson)
    End Sub

    <Fact>
    Public Sub Peer_copy_vocabulary_exposes_all_13_reasons_without_changing_RemoteControlRefusal()
        Assert.Equal(9, RemoteControlRefusal.All.Count)
        Assert.Equal(3, RemoteControlPeerCopyVerbs.All.Count)
        Assert.True(RemoteControlPeerCopyVerbs.IsPeerCopyVerb("share peer-copy-start"))
        Assert.True(RemoteControlPeerCopyVerbs.IsPeerCopyVerb("share peer-copy-status"))
        Assert.True(RemoteControlPeerCopyVerbs.IsPeerCopyVerb("share peer-copy-cancel"))
        Assert.False(RemoteControlPeerCopyVerbs.IsPeerCopyVerb("share list"))

        Dim expected As String() = {
            "direct-unreachable", "host-key-mismatch", "pin-required", "protection-unsupported",
            "resource-not-found", "source-not-found", "source-denied", "destination-denied",
            "disk-full", "peer-disconnected", "controller-timeout", "copy-failed", "not-found"
        }
        Assert.Equal(13, RemoteControlPeerCopyReasons.All.Count)
        For Each token As String In expected
            Assert.True(RemoteControlPeerCopyReasons.IsKnown(token), token)
        Next
        Assert.False(RemoteControlPeerCopyReasons.IsKnown("not-permitted"))
    End Sub

    <Fact>
    Public Sub Offered_manifest_parses_array_item_kind_and_enum_directions()
        Dim pullOnlyJson As String =
            "{""cliVersion"":""1.37"",""commands"":[{""name"":""share peer-copy-start"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant""}," &
            """args"":[{""name"":""direction"",""kind"":""enum"",""enum"":[""pull""]},{""name"":""items"",""kind"":""array"",""items"":{""kind"":""string""},""required"":true}]}]}"
        Dim pullOnly As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(pullOnlyJson)
        Assert.NotNull(pullOnly)
        Assert.True(RemoteControlPeerCopyManifest.SupportsPeerCopy(pullOnly))
        Assert.True(RemoteControlPeerCopyManifest.SupportsDirection(pullOnly, "pull"))
        Assert.False(RemoteControlPeerCopyManifest.SupportsDirection(pullOnly, "push"))
        Assert.Equal("array", pullOnly.Verbs(0).Args(1).Kind)
        Assert.Equal("string", pullOnly.Verbs(0).Args(1).ItemKind)

        Dim bothJson As String =
            "{""cliVersion"":""1.37"",""commands"":[{""name"":""share peer-copy-start"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant""}," &
            """args"":[{""name"":""direction"",""kind"":""enum"",""values"":[""pull"",""push""]}]}]}"
        Dim both As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(bothJson)
        Assert.True(RemoteControlPeerCopyManifest.SupportsDirection(both, "pull"))
        Assert.True(RemoteControlPeerCopyManifest.SupportsDirection(both, "push"))
    End Sub

    <Fact>
    Public Sub Start_request_validation_and_wire_json_enforce_rule_38_bounds()
        Dim valid As New RemoteControlPeerCopyStartRequest(
            "pc_1-ok", "res-a", "res-b", {"a.jpg", "trip"}, "pull", "Photos/2026", "Inbox", "rename", 10)
        Dim invalidField As String = Nothing
        Assert.True(valid.Validate(invalidField))
        Dim wireJson As String = valid.ToArgsJson()
        Assert.Contains("""job-id"":""pc_1-ok""", wireJson)
        Assert.Contains("""items"":[""a.jpg"",""trip""]", wireJson)
        Assert.Contains("""collision"":""rename""", wireJson)
        Assert.Contains("""connect-timeout-seconds"":10", wireJson)
        Assert.DoesNotContain("password", wireJson, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("pin", wireJson, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("fingerprint", wireJson, StringComparison.OrdinalIgnoreCase)

        Dim badCases As New List(Of Tuple(Of RemoteControlPeerCopyStartRequest, String)) From {
            Tuple.Create(New RemoteControlPeerCopyStartRequest("bad id!", "res-a", "res-b", {"a.jpg"}), "job-id"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "mirror"), "direction"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "pull", "/abs"), "src-path"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "pull", "", "../escape"), "dst-path"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", New String() {}), "items"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg", "a.jpg"}), "items"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"dir/file.jpg"}), "items"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {".."}), "items"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "pull", "", "", "overwrite"), "collision"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "pull", "", "", "rename", 2), "connect-timeout-seconds"),
            Tuple.Create(New RemoteControlPeerCopyStartRequest("pc-1", "res-a", "res-b", {"a.jpg"}, "pull", "", "", "rename", 31), "connect-timeout-seconds")
        }
        For Each pair As Tuple(Of RemoteControlPeerCopyStartRequest, String) In badCases
            Dim field As String = Nothing
            Assert.False(pair.Item1.Validate(field))
            Assert.Equal(pair.Item2, field)
        Next
    End Sub

    <Fact>
    Public Sub Fallback_classifier_enforces_host_key_mismatch_refusal_push_retry_and_partial_progress()
        Dim hkm As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            RemoteControlStatus.Refused, "host-key-mismatch", "pull", True, 0, False)
        Assert.True(hkm.IsSecurityRefusal)
        Assert.False(hkm.CanFallbackToRelayed)
        Assert.False(hkm.ShouldTryPush)

        Dim hkmMid As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            RemoteControlStatus.Failed, "host-key-mismatch", "pull", True, 3, True)
        Assert.True(hkmMid.IsSecurityRefusal)
        Assert.False(hkmMid.CanFallbackToRelayed)

        Dim tryPush As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            RemoteControlStatus.Refused, "direct-unreachable", "pull", True, 0, False)
        Assert.True(tryPush.ShouldTryPush)
        Assert.True(tryPush.CanFallbackToRelayed)

        Dim relayOnly As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            RemoteControlStatus.Refused, "direct-unreachable", "pull", False, 0, False)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, relayOnly.Action)

        Dim partialFb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
            RemoteControlStatus.Failed, "peer-disconnected", "pull", True, 2, True)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackUnverifiedOnly, partialFb.Action)
        Assert.True(partialFb.HasPartialProgress)

        For Each token As String In {"unsupported", "unknown-verb", "unavailable", "not-permitted", "declined", "busy", "timeout", "pin-required", "protection-unsupported", "resource-not-found"}
            Dim fb As RemoteControlPeerCopyFallback = RemoteControlPeerCopyClassifier.Classify(
                RemoteControlStatus.Refused, token, "pull", False, 0, False)
            Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackToRelayed, fb.Action)
        Next
    End Sub

    <Fact>
    Public Async Function Start_retries_push_once_on_direct_unreachable_and_never_bypasses_host_key_mismatch() As Task
        Dim dst As RemoteControlTargetDevice = Target("dev-dst", "Dst")
        Dim src As RemoteControlTargetDevice = Target("dev-src", "Src")
        Dim req As New RemoteControlPeerCopyStartRequest("pc-push-1", "res-a", "res-b", {"a.jpg"})

        Dim pushCarrier As New QueueCarrier(
            Function(t, rid, clear)
                If t.DeviceId = "dev-dst" Then
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Refused, 15, "direct-unreachable", "no route", Nothing))
                End If
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Accepted("{""jobId"":""pc-push-1"",""state"":""running"",""direction"":""push"",""transport"":""direct""}"))
            End Function)
        Dim started As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(pushCarrier, dst, req, src, sourceAdvertisesPush:=True)
        Assert.True(started.Accepted)
        Assert.True(started.UsedPushFallback)
        Assert.Equal("dev-src", started.ExecutorDeviceId)
        Assert.Equal("push", started.Direction)
        Assert.Equal(2, pushCarrier.Calls.Count)
        Assert.Contains("""direction"":""push""", pushCarrier.Calls(1).Item3)

        Dim hkmCarrier As New QueueCarrier(
            Function(t, rid, clear)
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Refused, 12, "host-key-mismatch", "mismatch", Nothing))
            End Function)
        Dim refused As RemoteControlPeerCopyStartResult = Await RemoteControlPeerCopyClient.StartAsync(hkmCarrier, dst, req, src, sourceAdvertisesPush:=True)
        Assert.False(refused.Accepted)
        Assert.True(refused.Fallback.IsSecurityRefusal)
        Assert.Equal(1, hkmCarrier.Calls.Count)
    End Function

    <Fact>
    Public Async Function CollectStatusAsync_paginates_completed_items_and_failures_independently() As Task
        Dim executor As RemoteControlTargetDevice = Target("dev-dst", "Dst")
        Dim stepIndex As Integer = 0
        Dim carrier As New QueueCarrier(
            Function(t, rid, clear)
                stepIndex += 1
                If stepIndex = 1 Then
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(
                        "{""jobId"":""pc-pg"",""state"":""partial"",""direction"":""pull"",""transport"":""direct""," &
                        """filesDone"":2,""filesTotal"":3,""bytesDone"":100,""bytesTotal"":150,""completedCount"":2,""failedCount"":2," &
                        """completedItems"":[{""name"":""a.jpg"",""targetName"":""a.jpg"",""files"":1,""bytes"":50,""verified"":true}]," &
                        """moreCompleted"":true,""failures"":[{""item"":""bad.bin"",""path"":""bad.bin"",""reason"":""source-denied""}]," &
                        """moreFailures"":true,""reason"":""copy-failed"",""updatedAt"":""2026-12-29T12:00:00Z"",""doneAt"":""2026-12-29T12:00:05Z""}"))
                End If
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(
                    "{""jobId"":""pc-pg"",""state"":""partial"",""direction"":""pull"",""transport"":""direct""," &
                    """filesDone"":2,""filesTotal"":3,""bytesDone"":100,""bytesTotal"":150,""completedCount"":2,""failedCount"":2," &
                    """completedItems"":[{""name"":""b.jpg"",""targetName"":""b (2).jpg"",""files"":1,""bytes"":50,""verified"":true}]," &
                    """moreCompleted"":false,""failures"":[{""item"":""dir"",""path"":""dir/c.jpg"",""reason"":""disk-full""}]," &
                    """moreFailures"":false,""reason"":""copy-failed"",""updatedAt"":""2026-12-29T12:00:05Z"",""doneAt"":""2026-12-29T12:00:05Z""}"))
            End Function)

        Dim merged As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrier, executor, "pc-pg", pageLimit:=1)
        Assert.True(merged.Succeeded)
        Assert.True(merged.IsTerminal)
        Assert.Equal(2, merged.CompletedItems.Count)
        Assert.Equal("b (2).jpg", merged.CompletedItems(1).TargetName)
        Assert.Equal(2, merged.Failures.Count)
        Assert.False(merged.MoreCompleted)
        Assert.False(merged.MoreFailures)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.FallbackUnverifiedOnly, merged.Fallback.Action)
        Assert.Contains("""item-offset"":1", carrier.Calls(1).Item3)
        Assert.Contains("""failure-offset"":1", carrier.Calls(1).Item3)

        Dim remaining As IReadOnlyList(Of String) = RemoteControlPeerCopyClassifier.ComputeRemainingUnverifiedItems(
            {"a.jpg", "b.jpg", "bad.bin", "dir"}, merged.CompletedItems)
        Assert.Equal({"bad.bin", "dir"}, remaining.ToArray())
    End Function

    <Fact>
    Public Async Function Move_helper_deletes_only_verified_source_items() As Task
        Dim requested As String() = {"ok.jpg", "partial-dir", "missing.jpg"}
        Dim completed As RemoteControlPeerCopyCompletedItem() = {
            New RemoteControlPeerCopyCompletedItem("ok.jpg", "ok.jpg", 1, 100, True),
            New RemoteControlPeerCopyCompletedItem("partial-dir", "partial-dir", 2, 200, False)
        }
        Dim deletedCalls As New List(Of String)()
        Dim result As RemoteControlPeerCopyMoveDeleteResult = Await RemoteControlPeerCopyMoveHelper.DeleteVerifiedSourceItemsAsync(
            requested, completed,
            Function(item, ct)
                deletedCalls.Add(item)
                Return Task.FromResult(True)
            End Function)
        Assert.Equal({"ok.jpg"}, deletedCalls.ToArray())
        Assert.Equal({"ok.jpg"}, result.DeletedItems.ToArray())
        Assert.Equal({"partial-dir", "missing.jpg"}, result.SkippedUnverifiedItems.ToArray())
        Assert.Empty(result.DeleteFailedItems)
    End Function

    <Fact>
    Public Async Function CancelAsync_parses_cancelled_true_and_false() As Task
        Dim executor As RemoteControlTargetDevice = Target("dev-dst", "Dst")
        Dim carrier As New QueueCarrier(
            Function(t, rid, clear)
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done("{""jobId"":""pc-c"",""cancelled"":true}"))
            End Function)
        Dim res As RemoteControlPeerCopyCancelResult = Await RemoteControlPeerCopyClient.CancelAsync(carrier, executor, "pc-c")
        Assert.True(res.Succeeded)
        Assert.True(res.Cancelled)
        Assert.Equal("pc-c", res.JobId)
    End Function

    <Fact>
    Public Sub Validation_rejects_drive_relative_colon_and_windows_normalized_names()
        Dim badNames As String() = {
            "C:version.dll", "T:planted.dll", "shot 12:30.png", "file.txt:stream",
            "...", ".. ", ". ", "name.", "name "
        }
        For Each bad As String In badNames
            Assert.False(RemoteControlPeerCopyValidation.IsValidItemName(bad), "item: " & bad)
            Assert.False(RemoteControlPeerCopyValidation.IsValidRelativePath("sub/" & bad), "rel: " & bad)
        Next
        Assert.True(RemoteControlPeerCopyValidation.IsValidItemName("a.jpg"))
        Assert.True(RemoteControlPeerCopyValidation.IsValidItemName("my folder (2)"))
        Assert.True(RemoteControlPeerCopyValidation.IsValidRelativePath("Photos/2026/a.jpg"))
    End Sub

    <Fact>
    Public Sub Status_parses_current_files_and_reads_an_older_page_without_them()
        Dim older As RemoteControlPeerCopyStatusResult = RemoteControlPeerCopyStatusResult.FromAnswer(RemoteControlAnswer.Done(
            "{""jobId"":""pc"",""state"":""running"",""currentFile"":""a.jpg""}"))
        Assert.True(older.Succeeded)
        Assert.False(older.ReportsCurrentFiles)
        Assert.Empty(older.CurrentFiles)
        Assert.Equal("a.jpg", older.CurrentFile)

        Dim newer As RemoteControlPeerCopyStatusResult = RemoteControlPeerCopyStatusResult.FromAnswer(RemoteControlAnswer.Done(
            "{""jobId"":""pc"",""state"":""running"",""currentFile"":""b.jpg""," &
            """currentFiles"":[{""path"":""a.jpg"",""bytesDone"":3,""bytesTotal"":10},{""path"":""b.jpg"",""bytesDone"":0,""bytesTotal"":7}]}"))
        Assert.True(newer.ReportsCurrentFiles)
        Assert.Equal(2, newer.CurrentFiles.Count)
        Assert.Equal("a.jpg", newer.CurrentFiles(0).Path)
        Assert.Equal(3L, newer.CurrentFiles(0).BytesDone)
        Assert.Equal(10L, newer.CurrentFiles(0).BytesTotal)
    End Sub

    <Fact>
    Public Async Function Status_poll_failures_never_trigger_relayed_fallback_and_preserve_partial_progress() As Task
        Dim nullRes As RemoteControlPeerCopyStatusResult = RemoteControlPeerCopyStatusResult.FromAnswer(Nothing)
        Assert.False(nullRes.Succeeded)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.SurfaceError, nullRes.Fallback.Action)
        Assert.False(nullRes.Fallback.CanFallbackToRelayed)

        For Each reason As String In {"unavailable", "not-found", "busy", "timeout"}
            Dim ans As RemoteControlAnswer = RemoteControlAnswer.Create(RemoteControlStatus.Failed, 1, reason, "poll error", Nothing)
            Dim parsed As RemoteControlPeerCopyStatusResult = RemoteControlPeerCopyStatusResult.FromAnswer(ans)
            Assert.False(parsed.Succeeded)
            Assert.Equal(RemoteControlPeerCopyFallbackAction.SurfaceError, parsed.Fallback.Action)
            Assert.False(parsed.Fallback.CanFallbackToRelayed)
        Next

        Dim executor As RemoteControlTargetDevice = Target("dev-dst", "Dst")
        Dim callCount As Integer = 0
        Dim carrier As New QueueCarrier(
            Function(t, rid, clear)
                callCount += 1
                If callCount = 1 Then
                    Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Done(
                        "{""jobId"":""pc-poll"",""state"":""running"",""direction"":""pull"",""transport"":""direct""," &
                        """filesDone"":900,""filesTotal"":1000,""bytesDone"":9000,""bytesTotal"":10000,""completedCount"":2,""failedCount"":0," &
                        """completedItems"":[{""name"":""a.jpg"",""targetName"":""a.jpg"",""files"":1,""bytes"":10,""verified"":true}]," &
                        """moreCompleted"":true,""failures"":[],""moreFailures"":false,""reason"":"""",""updatedAt"":""2026-12-29T12:00:00Z"",""doneAt"":""""}"))
                End If
                Return RemoteControlCarrierReply.Sealed(RemoteControlAnswer.Create(RemoteControlStatus.Failed, 1, "unavailable", "stream down", Nothing))
            End Function)

        Dim merged As RemoteControlPeerCopyStatusResult = Await RemoteControlPeerCopyClient.CollectStatusAsync(carrier, executor, "pc-poll", pageLimit:=1)
        Assert.False(merged.Succeeded)
        Assert.Equal("unavailable", merged.Reason)
        Assert.Equal(900L, merged.FilesDone)
        Assert.Single(merged.CompletedItems)
        Assert.Equal(RemoteControlPeerCopyFallbackAction.SurfaceError, merged.Fallback.Action)
        Assert.False(merged.Fallback.CanFallbackToRelayed)
    End Function

    <Fact>
    Public Async Function Move_helper_status_overload_requires_complete_terminal_matching_job_without_failures() As Task
        Dim requested As String() = {"ok.jpg", "conflict.jpg", "failed.jpg"}
        Dim completed As RemoteControlPeerCopyCompletedItem() = {
            New RemoteControlPeerCopyCompletedItem("ok.jpg", "ok.jpg", 1, 10, True),
            New RemoteControlPeerCopyCompletedItem("conflict.jpg", "conflict.jpg", 1, 10, True),
            New RemoteControlPeerCopyCompletedItem("conflict.jpg", "conflict.jpg", 1, 10, False),
            New RemoteControlPeerCopyCompletedItem("failed.jpg", "failed.jpg", 1, 10, True)
        }
        Dim failures As RemoteControlPeerCopyFailure() = {
            New RemoteControlPeerCopyFailure("failed.jpg", "failed.jpg/sub.bin", "source-denied")
        }

        ' Basic overload rejects item with both verified and unverified entries.
        Assert.Equal({"ok.jpg", "failed.jpg"}, RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requested, completed).ToArray())

        ' Non-terminal -> empty
        Dim running As New RemoteControlPeerCopyStatusResult(True, RemoteControlStatus.Done, 0, "", "j1",
            RemoteControlPeerCopyState.Running, "running", "pull", "direct", 1, 3, 10, 30, "", 4, 1,
            completed, False, failures, False, "", "", "")
        Assert.Empty(RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requested, running, "j1"))

        ' Failed poll -> empty
        Dim failedPoll As New RemoteControlPeerCopyStatusResult(False, RemoteControlStatus.Failed, 1, "unavailable", "j1",
            RemoteControlPeerCopyState.Done, "done", "pull", "direct", 1, 1, 10, 10, "", 4, 0,
            completed, False, Nothing, False, "", "", "")
        Assert.Empty(RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requested, failedPoll, "j1"))

        ' Incomplete pagination -> empty
        Dim moreItems As New RemoteControlPeerCopyStatusResult(True, RemoteControlStatus.Done, 0, "", "j1",
            RemoteControlPeerCopyState.Done, "done", "pull", "direct", 1, 1, 10, 10, "", 4, 0,
            completed, True, Nothing, False, "", "", "")
        Assert.Empty(RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requested, moreItems, "j1"))

        ' Mismatched jobId -> empty
        Dim terminal As New RemoteControlPeerCopyStatusResult(True, RemoteControlStatus.Done, 0, "", "j1",
            RemoteControlPeerCopyState.[Partial], "partial", "pull", "direct", 1, 3, 10, 30, "", 4, 1,
            completed, False, failures, False, "source-denied", "", "")
        Assert.Empty(RemoteControlPeerCopyMoveHelper.FilterDeletableItems(requested, terminal, "other-job"))

        ' Matching terminal complete status -> only ok.jpg (excludes conflict.jpg and failed.jpg)
        Dim deleted As New List(Of String)()
        Dim res As RemoteControlPeerCopyMoveDeleteResult = Await RemoteControlPeerCopyMoveHelper.DeleteVerifiedSourceItemsAsync(
            requested, terminal, "j1",
            Function(item, ct)
                deleted.Add(item)
                Return Task.FromResult(True)
            End Function)
        Assert.Equal({"ok.jpg"}, deleted.ToArray())
        Assert.Equal({"conflict.jpg", "failed.jpg"}, res.SkippedUnverifiedItems.ToArray())
    End Function

End Class

#If Not NETFRAMEWORK Then
''' <summary>
''' FMSWIN-1512 net10.0-windows tests covering RemoteCommandAnswers array parsing, ExchangeCommandTarget
''' generalized out-of-band bypass and live permission watch seam, and ExchangeKitPeerCopy public surface.
''' </summary>
Public Class RemoteControlPeerCopyTargetTests

    Private NotInheritable Class BlockingContextRunner
        Implements IRemoteControlVerbRunner, IRemoteControlContextAwareRunner

        Public ReadOnly SlowStarted As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Public ReadOnly SlowGate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Public ReadOnly Executed As New List(Of String)()
        Public CapturedContext As RemoteControlExecutionContext

        Public Function RunAsync(verb As String, argsJson As String, controller As RemoteControlControllerRef, ct As CancellationToken,
                                 Optional stillPermitted As Func(Of Boolean) = Nothing) As Task(Of RemoteControlAnswer) Implements IRemoteControlVerbRunner.RunAsync
            Return Task.FromResult(RemoteControlAnswer.Done("{""ok"":true}"))
        End Function

        Public Async Function RunWithContextAsync(context As RemoteControlExecutionContext, argsJson As String,
                                                  ct As CancellationToken) As Task(Of RemoteControlAnswer) Implements IRemoteControlContextAwareRunner.RunWithContextAsync
            SyncLock Executed
                Executed.Add(context.Verb)
            End SyncLock
            If String.Equals(context.Verb, "status", StringComparison.Ordinal) Then
                CapturedContext = context
                SlowStarted.TrySetResult(True)
                Await SlowGate.Task.ConfigureAwait(False)
                Return RemoteControlAnswer.Done("{""slow"":true}")
            End If
            If String.Equals(context.Verb, RemoteControlPeerCopyVerbs.Status, StringComparison.Ordinal) Then
                Return RemoteControlAnswer.Done("{""jobId"":""j1"",""state"":""running""}")
            End If
            If String.Equals(context.Verb, RemoteControlPeerCopyVerbs.Cancel, StringComparison.Ordinal) Then
                Return RemoteControlAnswer.Done("{""jobId"":""j1"",""cancelled"":true}")
            End If
            Return RemoteControlAnswer.Done("{""verb"":""" & context.Verb & """}")
        End Function
    End Class

    Private Shared Function PeerCopyCatalogue() As RemoteControlVerbCatalogue
        Return New RemoteControlVerbCatalogue({
            New RemoteControlVerbInfo("status", RemoteControlRisk.Safe, RemoteControlConfirm.Grant, Array.Empty(Of String)()),
            New RemoteControlVerbInfo(RemoteControlPeerCopyVerbs.Start, RemoteControlRisk.WritesUserData, RemoteControlConfirm.Grant, {"job-id", "items"}),
            New RemoteControlVerbInfo(RemoteControlPeerCopyVerbs.Status, RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"job-id"}),
            New RemoteControlVerbInfo(RemoteControlPeerCopyVerbs.Cancel, RemoteControlRisk.Safe, RemoteControlConfirm.Grant, {"job-id"})
        })
    End Function

    <Fact>
    Public Sub RemoteCommandAnswers_parses_remote_string_array_and_rejects_invalid_shapes()
        Dim itemsArg As New AppManifestArg With {.Name = "items", .Kind = AppArgumentKind.Array, .Required = True}
        AppCommandsProtocol.SetArrayItemsKind(itemsArg, AppArgumentKind.String)
        Dim remoteSpec As New AppManifestCommand With {
            .Name = "share peer-copy-start",
            .Remote = AppManifestRemote.Grant("1.37"),
            .Args = New List(Of AppManifestArg) From {
                New AppManifestArg With {.Name = "job-id", .Kind = AppArgumentKind.String, .Required = True},
                itemsArg
            }
        }
        Dim words As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""job-id"":""pc-1"",""items"":[""a.jpg"",""b folder""]}", remoteSpec, words))
        Assert.Equal({"--job-id=pc-1", "--items=[""a.jpg"",""b folder""]"}, words.ToArray())
        Assert.True(AppCommandParser.ParseArguments(remoteSpec, words, AppCommandsProtocol.CreateParseOptions(allowRemoteArrayKind:=True)).IsParsed)

        For Each bad As String In {
            "{""items"":[[""nested""]]}",
            "{""items"":[1]}",
            "{""items"":[null]}",
            "{""items"":{""a"":1}}",
            "{""items"":""single""}",
            "{""job-id"":""a"",""job-id"":""b""}",
            "{""secret"":""nope"",""items"":[""a""]}"
        }
            Assert.False(RemoteCommandAnswers.TryArgWords(bad, remoteSpec, New List(Of String)()), bad)
        Next

        Dim localItemsArg As New AppManifestArg With {.Name = "items", .Kind = AppArgumentKind.Array, .Required = True}
        AppCommandsProtocol.SetArrayItemsKind(localItemsArg, AppArgumentKind.String)
        Dim localOnlySpec As New AppManifestCommand With {
            .Name = "local-only",
            .Args = New List(Of AppManifestArg) From {localItemsArg}
        }
        Assert.False(RemoteCommandAnswers.TryArgWords("{""items"":[""a.jpg""]}", localOnlySpec, New List(Of String)()))
    End Sub

    <Fact>
    Public Sub RemoteCommandAnswers_preserves_refused_status_for_peer_copy_reasons()
        Dim resp As New AppCommandResponse With {
            .RequestId = "r1", .Status = AppCommandStatus.Refused, .ExitCode = 15,
            .Reason = RemoteControlPeerCopyReasons.DirectUnreachable,
            .Extra = AppCommandsProtocol.CreateResponseExtra(remoteMessage:="Direct unreachable.")
        }
        Dim answer As RemoteControlAnswer = RemoteCommandAnswers.FromResponse(resp)
        Assert.Equal(RemoteControlStatus.Refused, answer.Status)
        Assert.Equal(15, answer.ExitCode)
        Assert.Equal("direct-unreachable", answer.Reason)
    End Sub

    <Fact>
    Public Async Function Out_of_band_peer_copy_status_and_cancel_bypass_blocked_serial_queue() As Task
        Using rig As New CommandRig(tick:=True, switchOn:=True)
            Dim runner As New BlockingContextRunner()
            rig.Ports.Catalogue = PeerCopyCatalogue()
            rig.Ports.Runner = runner
            rig.Target.Dispose()
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            Dim now As String = RemoteControlTime.Format(rig.Now)
            Dim slowTask As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(
                "{""v"":1,""verb"":""status"",""args"":{},""issuedAt"":""" & now & """,""ttlSeconds"":120}", "req-slow"), CancellationToken.None)
            Assert.True(Await runner.SlowStarted.Task.WaitAsync(TimeSpan.FromSeconds(2)))

            Dim statusTask As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(
                "{""v"":1,""verb"":""share peer-copy-status"",""args"":{""job-id"":""j1""},""issuedAt"":""" & now & """,""ttlSeconds"":120}", "req-st"), CancellationToken.None)
            Dim cancelTask As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(
                "{""v"":1,""verb"":""share peer-copy-cancel"",""args"":{""job-id"":""j1""},""issuedAt"":""" & now & """,""ttlSeconds"":120}", "req-cx"), CancellationToken.None)

            Await Task.WhenAll(statusTask, cancelTask).WaitAsync(TimeSpan.FromSeconds(2))
            Assert.Equal(2, rig.Channel.Sent().Count)
            Assert.Contains(RemoteControlPeerCopyVerbs.Status, runner.Executed)
            Assert.Contains(RemoteControlPeerCopyVerbs.Cancel, runner.Executed)
            Assert.NotNull(runner.CapturedContext)
            Assert.Equal("req-slow", runner.CapturedContext.RequestId)

            ' Foreign/untrusted box cannot open during peek, stays queued behind slowTask, and is dropped (rule 4).
            Dim rogueKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim rogueTask As Task = rig.Target.HandleRequestAsync(rig.Channel, rig.Frame(
                "{""v"":1,""verb"":""share peer-copy-status"",""args"":{""job-id"":""j1""},""issuedAt"":""" & now & """,""ttlSeconds"":120}", "req-rogue", rogueKey, "dev-rogue"), CancellationToken.None)
            Assert.False(rogueTask.IsCompleted)

            runner.SlowGate.TrySetResult(True)
            Await Task.WhenAll(slowTask, rogueTask).WaitAsync(TimeSpan.FromSeconds(2))
            Assert.Equal(3, rig.Channel.Sent().Count)
        End Using
    End Function

    <Fact>
    Public Sub Permission_watch_cancels_on_switch_off_grant_removal_key_change_and_mode_downgrade()
        Using rig As New CommandRig(tick:=True, switchOn:=True)
            Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            rig.Ports.Catalogue = PeerCopyCatalogue()
            rig.Ports.AccessMode = modeStore
            rig.Ports.IsPersonalCircleMember = Function(devId) String.Equals(devId, CommandRig.ControllerId, StringComparison.Ordinal)
            rig.Target.Dispose()
            rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

            Dim controller As New RemoteControlControllerRef(CommandRig.ControllerId, rig.ControllerKey.Kem, "Ctrl")
            Dim revokedCount As Integer = 0

            ' 1. Switch off cancels watch
            Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(rig.Channel, controller, "status", Sub() revokedCount += 1)
                modeStore.SetForTest(RemoteControlAccessMode.Strict)
                Assert.False(watch.IsRevoked)
                rig.CommandSwitch.SetForTest(False)
                Assert.True(watch.IsRevoked)
                Assert.True(watch.Token.IsCancellationRequested)
                Assert.Equal(1, revokedCount)
            End Using

            ' 2. Mode downgrade away from personal without strict grant cancels watch
            rig.CommandSwitch.SetForTest(True)
            modeStore.SetForTest(RemoteControlAccessMode.Personal)
            rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
            Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(rig.Channel, controller, RemoteControlPeerCopyVerbs.Start)
                Assert.True(watch.IsPermitted)
                modeStore.SetForTest(RemoteControlAccessMode.Strict)
                Assert.True(watch.IsRevoked)
            End Using

            ' 3. Trusted key change cancels watch via NotifyPermissionsChanged
            modeStore.SetForTest(RemoteControlAccessMode.Personal)
            Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(rig.Channel, controller, RemoteControlPeerCopyVerbs.Start)
                Assert.True(watch.IsPermitted)
                rig.Channel.Trust(CommandRig.ControllerId, "DIFFERENT-KEM")
                rig.Target.NotifyPermissionsChanged()
                Assert.True(watch.IsRevoked)
            End Using

            ' 4. Exchange session reconnect (new channel instance) updates trusted key view for live watches
            rig.Channel.Trust(CommandRig.ControllerId, rig.ControllerKey.Kem)
            Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(rig.Channel, controller, RemoteControlPeerCopyVerbs.Start)
                Assert.True(watch.IsPermitted)
                Dim reconnectedChannel As New MemoryCommandChannel(CommandRig.TargetId, rig.TargetKey)
                reconnectedChannel.Trust(CommandRig.ControllerId, "RECONNECTED-DIFFERENT-KEM")
                reconnectedChannel.Devices = {New RemoteControlDirectoryDevice(CommandRig.ControllerId, "RECONNECTED-DIFFERENT-KEM", True, "Ctrl")}
                rig.Target.OnDirectoryChanged(reconnectedChannel)
                Assert.True(watch.IsRevoked)
            End Using
        End Using
    End Sub

    Private NotInheritable Class ControllableCircleStore
        Implements IExchangeCircleStore

        Private ReadOnly _inner As IExchangeCircleStore
        Public SimulateContention As Boolean
        Public ForceExistsFalse As Boolean

        Public Sub New(inner As IExchangeCircleStore)
            _inner = inner
        End Sub

        Public Function Exists() As Boolean Implements IExchangeCircleStore.Exists
            If ForceExistsFalse Then Return False
            Return _inner.Exists()
        End Function

        Public Function TryLoad(ByRef state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.TryLoad
            state = Nothing
            If SimulateContention Then Return False
            Return _inner.TryLoad(state)
        End Function

        Public Function Save(state As ExchangeCircleState) As Boolean Implements IExchangeCircleStore.Save
            Return _inner.Save(state)
        End Function

        Public Function TryDelete() As Boolean Implements IExchangeCircleStore.TryDelete
            Return _inner.TryDelete()
        End Function

        Public Sub Delete() Implements IExchangeCircleStore.Delete
            _inner.Delete()
        End Sub
    End Class

    Private Shared Function MakeCircleState(circleId As String, secret As Byte(), epoch As UInteger,
                                            Optional removed As String() = Nothing,
                                            Optional trusted As String() = Nothing,
                                            Optional prevEpoch As UInteger = 0UI,
                                            Optional prevSecret As Byte() = Nothing) As ExchangeCircleState
        Dim state As ExchangeCircleState = Nothing
        Assert.True(ExchangeCircleState.TryCreate(circleId, secret, epoch, String.Empty, removed, state, trusted, prevEpoch, prevSecret))
        Return state
    End Function

    Private Shared Function MakeDeviceEnvelopeJson(deviceId As String, name As String, kem As String,
                                                   circleRecord As ExchangeCircleRecord,
                                                   Optional includeE2e As Boolean = True,
                                                   Optional includeCircleCap As Boolean = True) As String
        Dim caps As New List(Of String)()
        If includeE2e Then caps.Add(ExchangeCircleConstants.CapabilityE2e)
        If includeCircleCap Then caps.Add(ExchangeCircleConstants.CapabilityCircle)
        Dim capsJson As String = "[" & String.Join(",", caps.Select(Function(c) """" & c & """")) & "]"
        Dim keyJson As String = If(includeE2e AndAlso Not String.IsNullOrEmpty(kem),
                                   """e2eKey"":{""v"":1,""kem"":""" & kem & """},",
                                   String.Empty)
        Dim circleJson As String = If(circleRecord IsNot Nothing,
                                      """circle"":{""v"":" & circleRecord.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) &
                                      ",""id"":""" & circleRecord.Id &
                                      """,""epoch"":" & circleRecord.Epoch.ToString(System.Globalization.CultureInfo.InvariantCulture) &
                                      ",""tag"":""" & circleRecord.Tag & """},",
                                      String.Empty)
        Return "{""deviceId"":""" & deviceId & """,""deviceName"":""" & name & """,""product"":""fms-windows""," &
               """presence"":""online"",""capabilities"":" & capsJson & "," & keyJson & circleJson & """lastSeen"":""2026-12-30T12:00:00Z""}"
    End Function

    Private Shared Function MakeDirectoryEnvelope(revision As Long, deviceJsons As IEnumerable(Of String)) As ExchangeEnvelope
        Dim env As New ExchangeEnvelope(ExchangeEnvelopeTypes.Directory)
        env.SetNumber("revision", revision)
        env.SetRecords("devices", deviceJsons)
        env.SetRecords("resources", Array.Empty(Of String)())
        env.SetRecords("broadcasts", Array.Empty(Of String)())
        env.SetRecords("grants", Array.Empty(Of String)())
        Return env
    End Function

    Private Shared Function CreateCircleSession(targetId As String, targetKey As ExchangeDeviceKey,
                                                circleStore As IExchangeCircleStore,
                                                modeStore As IExchangeAccessModeStore,
                                                trustStore As IExchangeSealedTrustStore,
                                                ByRef scopeBytes As Byte()) As ExchangeControlSession
        Dim addr As ExchangeServerAddress = Nothing
        Assert.True(ExchangeServerAddress.TryParse("exchange.example.net:8443", addr))
        Assert.True(ExchangeCircleCrypto.TryBuildServerScope(String.Empty, addr.ToString(), "owner", scopeBytes))
        Dim opts As New ExchangeControlOptions With {
            .Server = addr,
            .Login = "owner",
            .Credentials = New ExchangeDeviceCredentials(targetId, "tok-test-1234567890"),
            .OwnKem = targetKey.Kem,
            .OwnKey = Function() ExchangeDeviceKey.FromPrivateScalar(targetKey.ExportPrivateScalar()),
            .CircleStore = circleStore,
            .AccessMode = modeStore,
            .SealedTrust = trustStore
        }
        Return New ExchangeControlSession(opts, Nothing)
    End Function

    <Fact>
    Public Sub Permission_watch_survives_circle_rotation_file_contention_and_directory_rebuild()
        Dim circleId As String = ExchangeIds.NewId()
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret3(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        System.Security.Cryptography.RandomNumberGenerator.Fill(secret1)
        System.Security.Cryptography.RandomNumberGenerator.Fill(secret2)
        System.Security.Cryptography.RandomNumberGenerator.Fill(secret3)

        Using rig As New CommandRig(tick:=False, switchOn:=False)
            Dim grace As TimeSpan = TimeSpan.FromSeconds(15)
            Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            Dim trustStore As New ExchangeMemorySealedTrustStore()
            Dim memCircle As New ExchangeMemoryCircleStore()
            Dim circleStore As New ControllableCircleStore(memCircle)
            Dim scopeBytes As Byte() = Nothing
            Dim session As ExchangeControlSession = CreateCircleSession(CommandRig.TargetId, rig.TargetKey, circleStore, modeStore, trustStore, scopeBytes)
            Dim channel As New ExchangeSessionCommandChannel(session)

            ' Save epoch 2 with prevEpoch 1 (unrelated device removed, controller still at epoch 1)
            Using st1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI, trusted:={CommandRig.ControllerId}),
                  st2 As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI, removed:={"dev-staging"}, trusted:={CommandRig.ControllerId}, prevEpoch:=1UI, prevSecret:=secret1),
                  st3 As ExchangeCircleState = MakeCircleState(circleId, secret3, 3UI, removed:={"dev-staging"}, trusted:={CommandRig.ControllerId}, prevEpoch:=2UI, prevSecret:=secret2)
                Assert.True(memCircle.Save(st2))
                Dim ctrlRecEp1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st1, scopeBytes, CommandRig.ControllerId, rig.ControllerKey.Kem)
                Dim ctrlRecEp3 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st3, scopeBytes, CommandRig.ControllerId, rig.ControllerKey.Kem)
                Dim targetRecEp2 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st2, scopeBytes, CommandRig.TargetId, rig.TargetKey.Kem)
                Assert.True(trustStore.Keep(CommandRig.TargetId, CommandRig.ControllerId, rig.ControllerKey.Kem))

                session.Model.ApplyDirectory(MakeDirectoryEnvelope(1L, {
                    MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp2),
                    MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", rig.ControllerKey.Kem, ctrlRecEp1)
                }))
                session.Sealed.Refresh()

                Assert.True(session.IsVerifiedCircleMember(CommandRig.ControllerId))

                rig.Ports.Catalogue = PeerCopyCatalogue()
                rig.Ports.AccessMode = modeStore
                rig.Ports.PermissionWatchGraceWindow = grace
                rig.Ports.EvaluatePersonalCircleMember = Function(devId, keyId) session.EvaluateControllerPermission(devId, keyId, True)
                rig.Ports.IsPersonalCircleMember = Function(devId) session.IsVerifiedCircleMember(devId)
                rig.Target.Dispose()
                rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

                Dim controller As New RemoteControlControllerRef(CommandRig.ControllerId, rig.ControllerKey.Kem, "Ctrl")
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                    ' (a) Unrelated device removed & controller still at PrevEpoch -> Permitted immediately
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)

                    ' (b) Transient circle-state.dat read contention -> stays alive and heals
                    circleStore.SimulateContention = True
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)
                    circleStore.SimulateContention = False
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)

                    ' (c) Transient empty directory rebuild -> stays alive and heals
                    session.Model.Clear()
                    session.Sealed.Refresh()
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)
                    session.Model.ApplyDirectory(MakeDirectoryEnvelope(2L, {
                        MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp2),
                        MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", rig.ControllerKey.Kem, ctrlRecEp1)
                    }))
                    session.Sealed.Refresh()
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)

                    ' (d) Transient epoch skew (controller ahead at epoch 3, target still at epoch 2) -> stays alive within grace, heals on adopt
                    session.Model.ApplyDirectory(MakeDirectoryEnvelope(3L, {
                        MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp2),
                        MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", rig.ControllerKey.Kem, ctrlRecEp3)
                    }))
                    session.Sealed.Refresh()
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)

                    ' Adopt epoch 3 -> heals cleanly
                    Assert.True(memCircle.Save(st3))
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)

                    ' Persistent skew past grace window revokes
                    session.Model.ApplyDirectory(MakeDirectoryEnvelope(4L, {
                        MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp2),
                        MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", rig.ControllerKey.Kem, ctrlRecEp1)
                    }))
                    Assert.True(watch.IsPermitted)
                    Assert.False(watch.IsRevoked)
                    rig.Now = rig.Now.Add(grace).AddSeconds(1)
                    Assert.False(watch.IsPermitted)
                    Assert.True(watch.IsRevoked)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub Permission_watch_hard_revokes_immediately_on_controller_removal_switch_off_grant_removal_and_key_change()
        Dim circleId As String = ExchangeIds.NewId()
        Dim secret1(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        Dim secret2(ExchangeCircleConstants.CircleSecretBytes - 1) As Byte
        System.Security.Cryptography.RandomNumberGenerator.Fill(secret1)
        System.Security.Cryptography.RandomNumberGenerator.Fill(secret2)

        Using rig As New CommandRig(tick:=True, switchOn:=True)
            Dim grace As TimeSpan = TimeSpan.FromSeconds(15)
            Dim modeStore As New ExchangeMemoryAccessModeStore(RemoteControlAccessMode.Personal)
            Dim trustStore As New ExchangeMemorySealedTrustStore()
            Dim memCircle As New ExchangeMemoryCircleStore()
            Dim circleStore As New ControllableCircleStore(memCircle)
            Dim scopeBytes As Byte() = Nothing
            Dim session As ExchangeControlSession = CreateCircleSession(CommandRig.TargetId, rig.TargetKey, circleStore, modeStore, trustStore, scopeBytes)
            Dim channel As New ExchangeSessionCommandChannel(session)

            Using st1 As ExchangeCircleState = MakeCircleState(circleId, secret1, 1UI, trusted:={CommandRig.ControllerId}),
                  st2WithCtrlRemoved As ExchangeCircleState = MakeCircleState(circleId, secret2, 2UI, removed:={CommandRig.ControllerId}, prevEpoch:=1UI, prevSecret:=secret1)
                Assert.True(memCircle.Save(st1))
                Dim ctrlRecEp1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st1, scopeBytes, CommandRig.ControllerId, rig.ControllerKey.Kem)
                Dim targetRecEp1 As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st1, scopeBytes, CommandRig.TargetId, rig.TargetKey.Kem)
                Assert.True(trustStore.Keep(CommandRig.TargetId, CommandRig.ControllerId, rig.ControllerKey.Kem))

                rig.Ports.Catalogue = PeerCopyCatalogue()
                rig.Ports.AccessMode = modeStore
                rig.Ports.PermissionWatchGraceWindow = grace
                rig.Ports.EvaluatePersonalCircleMember = Function(devId, keyId) session.EvaluateControllerPermission(devId, keyId, True)
                rig.Ports.IsPersonalCircleMember = Function(devId) session.IsVerifiedCircleMember(devId)
                rig.Target.Dispose()
                rig.Target = New ExchangeCommandTarget(RemoteControlTestKit.KitEntryId, rig.Ports)

                Dim controller As New RemoteControlControllerRef(CommandRig.ControllerId, rig.ControllerKey.Kem, "Ctrl")
                Dim ResetHealthy As Action =
                    Sub()
                        modeStore.SetForTest(RemoteControlAccessMode.Personal)
                        circleStore.ForceExistsFalse = False
                        circleStore.SimulateContention = False
                        rig.CommandSwitch.SetForTest(True)
                        memCircle.Save(st1)
                        trustStore.Forget(CommandRig.TargetId, CommandRig.ControllerId)
                        trustStore.Keep(CommandRig.TargetId, CommandRig.ControllerId, rig.ControllerKey.Kem)
                        rig.Target.UpdateSettings(Function(s) s.TickController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId, rig.ControllerKey.Kem, "Ctrl"))
                        session.Model.ApplyDirectory(MakeDirectoryEnvelope(10L, {
                            MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp1),
                            MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", rig.ControllerKey.Kem, ctrlRecEp1)
                        }))
                        session.Sealed.Refresh()
                    End Sub

                ' 1. Controller added to RemovedDeviceIds (even while record is still at PrevEpoch) -> immediate hard revoke
                ResetHealthy()
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                    Assert.True(watch.IsPermitted)
                    rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
                    Assert.True(memCircle.Save(st2WithCtrlRemoved))
                    Assert.False(watch.IsPermitted)
                    Assert.True(watch.IsRevoked)
                End Using

                ' 2. Controller removed from populated directory snapshot -> immediate hard revoke
                ResetHealthy()
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                    Assert.True(watch.IsPermitted)
                    session.Model.ApplyDirectory(MakeDirectoryEnvelope(11L, {
                        MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp1)
                    }))
                    session.Sealed.Refresh()
                    Assert.False(watch.IsPermitted)
                    Assert.True(watch.IsRevoked)
                End Using

                ' 3. Circle store deleted (unlinked) in Personal mode without strict grant -> immediate hard revoke
                ResetHealthy()
                rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                    Assert.True(watch.IsPermitted)
                    circleStore.ForceExistsFalse = True
                    Assert.False(watch.IsPermitted)
                    Assert.True(watch.IsRevoked)
                End Using

                ' 4. Listening switch turned OFF in Strict mode -> immediate hard revoke
                ResetHealthy()
                modeStore.SetForTest(RemoteControlAccessMode.Strict)
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, "status")
                    Assert.True(watch.IsPermitted)
                    rig.CommandSwitch.SetForTest(False)
                    Assert.True(watch.IsRevoked)
                End Using

                ' 5. Explicit grant removed in Strict mode -> immediate hard revoke
                ResetHealthy()
                modeStore.SetForTest(RemoteControlAccessMode.Strict)
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, "status")
                    Assert.True(watch.IsPermitted)
                    rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
                    Assert.True(watch.IsRevoked)
                End Using

                ' 6. Controller key changed -> immediate hard revoke
                ResetHealthy()
                Using otherKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                        Assert.True(watch.IsPermitted)
                        Dim altRec As ExchangeCircleRecord = ExchangeCircleCrypto.BuildCircleRecord(st1, scopeBytes, CommandRig.ControllerId, otherKey.Kem)
                        session.Model.ApplyDirectory(MakeDirectoryEnvelope(12L, {
                            MakeDeviceEnvelopeJson(CommandRig.TargetId, "Target", rig.TargetKey.Kem, targetRecEp1),
                            MakeDeviceEnvelopeJson(CommandRig.ControllerId, "Ctrl", otherKey.Kem, altRec)
                        }))
                        session.Sealed.Refresh()
                        Assert.False(watch.IsPermitted)
                        Assert.True(watch.IsRevoked)
                    End Using
                End Using

                ' 7. Mode downgrade Personal -> Strict without strict grant -> immediate hard revoke
                ResetHealthy()
                rig.Target.UpdateSettings(Function(s) s.WithoutController(RemoteControlTestKit.KitEntryId, CommandRig.ControllerId))
                Using watch As ExchangeCommandPermissionWatch = rig.Target.CreatePermissionWatch(channel, controller, RemoteControlPeerCopyVerbs.Start)
                    Assert.True(watch.IsPermitted)
                    modeStore.SetForTest(RemoteControlAccessMode.Strict)
                    Assert.True(watch.IsRevoked)
                End Using
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub ExchangeKitPeerCopy_supports_commands_and_classifies_results()
        Dim pullOnly As New RemoteControlOfferedManifestMockHelper()
        Assert.True(ExchangeKitPeerCopy.SupportsPeerCopy(pullOnly.Commands))
        Assert.True(ExchangeKitPeerCopy.SupportsDirection(pullOnly.Commands, "pull"))
        Assert.False(ExchangeKitPeerCopy.SupportsDirection(pullOnly.Commands, "push"))

        Dim res As New ExchangeKitCommandResult(RemoteControlAnswer.Create(RemoteControlStatus.Refused, 12, "host-key-mismatch", "bad", Nothing))
        Assert.True(ExchangeKitPeerCopy.ClassifyFallback(res, "pull", True).IsSecurityRefusal)
    End Sub

    Private NotInheritable Class RemoteControlOfferedManifestMockHelper
        Public ReadOnly Commands As IReadOnlyList(Of ExchangeKitRemoteCommand)

        Public Sub New()
            Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(
                "{""cliVersion"":""1.37"",""commands"":[{""name"":""share peer-copy-start"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant""}," &
                """args"":[{""name"":""direction"",""kind"":""enum"",""values"":[""pull""]},{""name"":""items"",""kind"":""array"",""items"":{""kind"":""string""}}]}]}")
            Commands = manifest.Verbs.Select(Function(v) New ExchangeKitRemoteCommand(v)).ToList().AsReadOnly()
        End Sub
    End Class

End Class
#End If
