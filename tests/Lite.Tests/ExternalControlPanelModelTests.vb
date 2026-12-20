#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' FMSWIN-0776 (REMOTE-CONTROL 0.20, WINDOW.md 0.20): pure unit tests for the two-view panel model -
''' C1 reachable-first ordering and initial target resolution, dual-role view defaults and switch-on
''' routing, C2 fixed intent group order, omitted verbs and conditional power-cancel, live remote.access
''' filtering with backward compatibility, remote.title / summary fallback, inline required vs optional
''' fields, and inline list row extraction.
''' </summary>
Public Class ExternalControlPanelModelTests

    Private Shared Function Target(id As String, name As String, online As Boolean, transport As RemoteControlTransportKind, kem As String,
                                   Optional program As String = "FastMediaSorter") As RemoteControlTargetDevice
        Return New RemoteControlTargetDevice(id, name, program, transport, online, If(online, "", "2026-12-13T00:00:00Z"), kem)
    End Function

    <Fact>
    Public Sub OrderTargets_places_reachable_devices_first_and_unreachable_last()
        Dim offlineServer = Target("d1", "Offline PC", False, RemoteControlTransportKind.Server, "KEM-1")
        Dim driveDevice = Target("d2", "Drive Phone", False, RemoteControlTransportKind.Drive, "KEM-2")
        Dim keylessOnline = Target("d3", "Keyless PC", True, RemoteControlTransportKind.Server, "")
        Dim onlineServer = Target("d4", "Online PC", True, RemoteControlTransportKind.Server, "KEM-4")

        Dim ordered = ExternalControlPanelModel.OrderTargets({offlineServer, driveDevice, keylessOnline, onlineServer})

        Assert.Equal(4, ordered.Count)
        Assert.True(ordered(0).IsReachable)
        Assert.True(ordered(1).IsReachable)
        Assert.Equal({"d2", "d4"}, {ordered(0).Device.DeviceId, ordered(1).Device.DeviceId})
        Assert.False(ordered(2).IsReachable)
        Assert.False(ordered(3).IsReachable)
        Assert.Equal({"d1", "d3"}, {ordered(2).Device.DeviceId, ordered(3).Device.DeviceId})
    End Sub

    <Fact>
    Public Sub ResolveInitialTarget_prefers_remembered_reachable_else_first_reachable()
        Dim offline = Target("d1", "Offline", False, RemoteControlTransportKind.Server, "K1")
        Dim reachA = Target("d2", "Reach A", True, RemoteControlTransportKind.Server, "K2")
        Dim reachB = Target("d3", "Reach B", False, RemoteControlTransportKind.Drive, "K3")

        Assert.Equal("d3", ExternalControlPanelModel.ResolveInitialTarget({offline, reachA, reachB}, "d3"))
        Assert.Equal("d2", ExternalControlPanelModel.ResolveInitialTarget({offline, reachA, reachB}, "d1"))
        Assert.Equal("d2", ExternalControlPanelModel.ResolveInitialTarget({offline, reachA, reachB}, "missing"))
        Assert.Null(ExternalControlPanelModel.ResolveInitialTarget({offline}, "d1"))
    End Sub

    <Fact>
    Public Sub ResolveInitialView_remembers_last_view_defaults_to_control_and_opens_this_from_switch()
        Assert.Equal(ExternalControlView.ControlOthers, ExternalControlPanelModel.ResolveInitialView("", False))
        Assert.Equal(ExternalControlView.ControlOthers, ExternalControlPanelModel.ResolveInitialView(ExternalControlKeys.ViewControl, False))
        Assert.Equal(ExternalControlView.ThisDevice, ExternalControlPanelModel.ResolveInitialView(ExternalControlKeys.ViewThis, False))
        Assert.Equal(ExternalControlView.ThisDevice, ExternalControlPanelModel.ResolveInitialView(ExternalControlKeys.ViewControl, True))
        Assert.Equal(ExternalControlView.ThisDevice, ExternalControlPanelModel.ResolveInitialView("", True))
    End Sub

    <Fact>
    Public Sub BuildPanel_orders_groups_by_intent_omits_meta_and_shows_power_cancel_only_during_countdown()
        Dim manifestJson As String =
            "{""cliVersion"":""1.10"",""product"":""FastMediaSorter"",""commands"":[" &
            "{""name"":""commands"",""summary"":""List"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""List commands"",""access"":""always""}}," &
            "{""name"":""status"",""summary"":""Status"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Check status"",""access"":""always""}}," &
            "{""name"":""exchange status"",""summary"":""Exchange"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Check exchange"",""access"":""always""}}," &
            "{""name"":""device status"",""summary"":""Dev"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Dev"",""access"":""always""}}," &
            "{""name"":""device volume-get"",""summary"":""Vol"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Vol"",""access"":""always""}}," &
            "{""name"":""device exec"",""summary"":""Run"",""risk"":""runs-code"",""remote"":{""confirm"":""grant"",""title"":""Run cmd"",""access"":""no-access""}," &
            """args"":[{""name"":""command"",""kind"":""string"",""required"":true,""title"":""Cmd""}]}," &
            "{""name"":""schedule run"",""summary"":""Run sched"",""risk"":""writes-user-data"",""remote"":{""confirm"":""grant"",""title"":""Run now"",""access"":""ask""}}," &
            "{""name"":""share list"",""summary"":""Share list"",""risk"":""reads-user-data"",""remote"":{""confirm"":""grant"",""title"":""Show"",""access"":""always""}}," &
            "{""name"":""broadcast list"",""summary"":""Bcast list"",""risk"":""reads-user-data"",""remote"":{""confirm"":""grant"",""title"":""Show"",""access"":""always""}}," &
            "{""name"":""show"",""summary"":""Show"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Show win"",""access"":""always""}}," &
            "{""name"":""device ring"",""summary"":""Ring"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Ring"",""access"":""always""}}," &
            "{""name"":""device power-cancel"",""summary"":""Cancel"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Cancel it"",""access"":""always""}}," &
            "{""name"":""device lock"",""summary"":""Lock"",""risk"":""device-power"",""remote"":{""confirm"":""grant"",""title"":""Lock"",""access"":""always""}}," &
            "{""name"":""device screen-off"",""summary"":""Screen off"",""risk"":""device-power"",""remote"":{""confirm"":""grant"",""title"":""Turn screen off"",""access"":""always""}}," &
            "{""name"":""device volume-set"",""summary"":""Vol"",""risk"":""safe"",""remote"":{""confirm"":""grant"",""title"":""Volume"",""access"":""always""}}" &
            "]}"
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(manifestJson)
        Assert.NotNull(manifest)

        Dim inactivePlan = ExternalControlPanelModel.BuildPanel(manifest, "FastMediaSorter", False)
        Assert.Equal({
            ExternalControlPanelGroupKind.Sound,
            ExternalControlPanelGroupKind.Screen,
            ExternalControlPanelGroupKind.Power,
            ExternalControlPanelGroupKind.Find,
            ExternalControlPanelGroupKind.Program,
            ExternalControlPanelGroupKind.Broadcasts,
            ExternalControlPanelGroupKind.Shares,
            ExternalControlPanelGroupKind.Schedule},
            inactivePlan.Groups.Select(Function(g) g.Kind).ToArray())
        Assert.Null(inactivePlan.FindVerb("device power-cancel"))
        Assert.Null(inactivePlan.FindVerb("status"))
        Assert.Null(inactivePlan.FindVerb("device volume-get"))
        Assert.Single(inactivePlan.DisallowedVerbs)
        Assert.Equal("device exec", inactivePlan.DisallowedVerbs(0).Verb.Name)

        Dim activePlan = ExternalControlPanelModel.BuildPanel(manifest, "FastMediaSorter", True)
        Assert.NotNull(activePlan.FindVerb("device power-cancel"))
    End Sub

    <Fact>
    Public Sub BuildPanel_treats_missing_remote_access_as_allowed_and_falls_back_from_title_to_summary()
        Dim manifestJson As String =
            "{""cliVersion"":""1.0"",""product"":""PhoneApp"",""commands"":[" &
            "{""name"":""custom action"",""summary"":""Do one thing. Ignore the second sentence!"",""risk"":""safe"",""remote"":{""confirm"":""grant""}," &
            """args"":[{""name"":""text"",""kind"":""string"",""required"":true},{""name"":""seconds"",""kind"":""integer"",""required"":false,""default"":""10""}]}" &
            "]}"
        Dim manifest As RemoteControlOfferedManifest = RemoteControlOfferedManifest.Parse(manifestJson)
        Assert.NotNull(manifest)

        Dim plan = ExternalControlPanelModel.BuildPanel(manifest, "PhoneApp", False)
        Assert.Empty(plan.DisallowedVerbs)
        Dim grp = Assert.Single(plan.Groups)
        Assert.Equal("PhoneApp", grp.Heading)
        Dim item = Assert.Single(grp.Verbs)
        Assert.True(item.UsedSummaryFallback)
        Assert.Equal("Do one thing", item.Caption)
        Assert.Equal("Do one thing..", item.ButtonCaption)
        Assert.Single(item.RequiredFields)
        Assert.Single(item.OptionalFields)
        Assert.Equal("text", item.RequiredFields(0).Name)
        Assert.Equal("seconds", item.OptionalFields(0).Name)
    End Sub

    <Fact>
    Public Sub ParseListRows_extracts_id_and_label_for_broadcasts_shares_and_schedule()
        Dim bcast = ExternalControlPanelModel.ParseListRows("broadcast list", "{""broadcasts"":[{""id"":""b1"",""title"":""Album stream""}]}")
        Assert.Single(bcast)
        Assert.Equal("id", bcast(0).ArgName)
        Assert.Equal("b1", bcast(0).ArgValue)
        Assert.Equal("Album stream", bcast(0).Label)

        Dim shares = ExternalControlPanelModel.ParseListRows("share list", "{""shares"":[{""folder"":""D:\\Photos"",""state"":""active""}]}")
        Assert.Single(shares)
        Assert.Equal("target", shares(0).ArgName)
        Assert.Equal("D:\Photos", shares(0).ArgValue)
        Assert.Equal("D:\Photos (active)", shares(0).Label)

        Dim sched = ExternalControlPanelModel.ParseListRows("schedule list", "{""operations"":[{""id"":""t9"",""name"":""Nightly sync"",""action"":""copy""}]}")
        Assert.Single(sched)
        Assert.Equal("target", sched(0).ArgName)
        Assert.Equal("t9", sched(0).ArgValue)
        Assert.Equal("Nightly sync (copy)", sched(0).Label)

        Dim schedFull = ExternalControlPanelModel.ParseListRows("schedule list",
            "{""operations"":[{""id"":""t10"",""name"":""Backups"",""action"":""backup"",""source"":""D:\\Photos"",""destination"":""E:\\Backup"",""startTime"":""03:00""}," &
            "{""id"":""t11"",""name"":""Trim"",""action"":""delete"",""source"":""D:\\Temp"",""destination"":"""",""startTime"":""04:30""}]}")
        Assert.Equal(2, schedFull.Count)
        Assert.Equal("Backups (backup) - D:\Photos -> E:\Backup - 03:00", schedFull(0).Label)
        Assert.Equal("Trim (delete) - D:\Temp - 04:30", schedFull(1).Label)
    End Sub

    <Fact>
    Public Sub PhoneQuestionVerbs_StandInFindGroup_AndAskCancelNeedsAWaitingQuestion()
        Assert.Equal(ExternalControlPanelGroupKind.Find, ExternalControlPanelModel.ClassifyGroup("device ask"))
        Assert.Equal(ExternalControlPanelGroupKind.Find, ExternalControlPanelModel.ClassifyGroup("device ask-cancel"))
        Assert.True(ExternalControlPanelModel.IsOmittedInPanel("device ask-cancel", False))
        Assert.False(ExternalControlPanelModel.IsOmittedInPanel("device ask-cancel", False, questionWaiting:=True))
        Assert.False(ExternalControlPanelModel.IsOmittedInPanel("device ask", False))
    End Sub

    <Fact>
    Public Sub ParseExchangeState_reads_connected_and_strips_port_and_ipv6_brackets()
        Assert.Equal("exchange.example.net", ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":""exchange.example.net:9443"",""since"":""2026-12-14T00:00:00Z"",""functions"":""files""}"))
        Assert.Equal("192.168.1.50", ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":""192.168.1.50:9443""}"))
        Assert.Equal("2001:db8::1", ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":""[2001:db8::1]:9443""}"))
        Assert.Equal("exchange.example.net", ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":""exchange.example.net""}"))
    End Sub

    <Fact>
    Public Sub ParseExchangeState_returns_empty_when_disconnected_missing_or_wrong_type_and_ignores_product_state()
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":false,""server"":""exchange.example.net:9443"",""state"":""connected""}"))
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""server"":""exchange.example.net:9443"",""state"":""connected""}"))
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":""true"",""server"":""exchange.example.net:9443"",""state"":""connected""}"))
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":1,""server"":""exchange.example.net:9443""}"))
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":""""}"))
        Assert.Equal(String.Empty, ExternalControlPanelModel.ParseExchangeState(
            "{""connected"":true,""server"":"":9443""}"))
    End Sub

End Class
#End If
