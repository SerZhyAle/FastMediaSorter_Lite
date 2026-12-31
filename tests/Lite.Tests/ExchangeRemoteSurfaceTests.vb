#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports Xunit
Imports fmsl.AppCommands
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0726 (REMOTE-CONTROL 0.15): pure unit tests for positional remote argument resolution,
''' viewer safe exchange/resource observation data, first-sign-in opt-in and one-time new-device
''' onboarding state, and controller localized verb labels.
''' </summary>
Public Class ExchangeRemoteSurfaceTests

    Private NotInheritable Class MemorySettings
        Implements IExchangeSettingsPort

        Private ReadOnly _values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(_values.TryGetValue(name, v), v, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            _values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            _values.Remove(name)
        End Sub
    End Class

    ''' <summary>The real switch over an in-memory store: off, as on a fresh install, and no registry is touched.</summary>
    Private Shared Function OffSwitch() As ExchangeRegistryCommandSwitch
        Return New ExchangeRegistryCommandSwitch(ExchangeCommandProgram.Viewer, New MemorySettings())
    End Function

    Private NotInheritable Class MemoryOnboardingStore
        Implements IExternalControlOnboardingStore

        Public State As New ExternalControlOnboardingState()
        Public SaveCount As Integer

        Public Function Load() As ExternalControlOnboardingState Implements IExternalControlOnboardingStore.Load
            Return State
        End Function

        Public Function Save(nextState As ExternalControlOnboardingState) As Boolean Implements IExternalControlOnboardingStore.Save
            State = nextState
            SaveCount += 1
            Return True
        End Function
    End Class

    ' --- TryArgWords positional + named argument resolution ------------------------------------------

    <Fact>
    Public Sub TryArgWords_maps_positional_args_after_double_dash_and_keeps_named_options()
        Dim shareManifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim shareAddWords As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""folder"":""D:\\Photos""}", shareManifest.Find("share add"), shareAddWords))
        Assert.Equal({"--", "D:\Photos"}, shareAddWords.ToArray())

        Dim shareRemoveWords As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""target"":""-dash-folder""}", shareManifest.Find("share remove"), shareRemoveWords))
        Assert.Equal({"--", "-dash-folder"}, shareRemoveWords.ToArray())

        Dim scheduleRunWords As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""wait"":true,""target"":""Nightly""}", shareManifest.Find("schedule run"), scheduleRunWords))
        Assert.Equal({"--wait=true", "--", "Nightly"}, scheduleRunWords.ToArray())

        Dim viewerManifest As AppCommandManifest = ViewerCommandTable.Build()
        Dim openWords As New List(Of String)()
        Assert.True(RemoteCommandAnswers.TryArgWords("{""no-back"":true,""target"":""C:\\Media""}", viewerManifest.Find("open"), openWords))
        Assert.Equal({"--no-back=true", "--", "C:\Media"}, openWords.ToArray())
    End Sub

    <Fact>
    Public Sub TryArgWords_rejects_unknown_argument_names_when_spec_is_supplied()
        Dim shareManifest As AppCommandManifest = ShareManagerCommandTable.Build()
        Dim words As New List(Of String)()
        Assert.False(RemoteCommandAnswers.TryArgWords("{""unknownKey"":""val""}", shareManifest.Find("broadcast stop"), words))
        Assert.False(RemoteCommandAnswers.TryArgWords("[1,2]", shareManifest.Find("broadcast stop"), words))
    End Sub

    <Fact>
    Public Sub ApplyElevationPolicy_aligns_advertised_access_with_elevation_refusals_across_manifests()
        For Each kept As String In {"commands", "version", "device status", "device volume-get", "device lock"}
            Assert.False(RemoteCommandAnswers.IsBlockedWhenElevated(kept), kept)
        Next
        For Each blocked As String In {"status", "exchange status", "show", "quit", "open", "file current", "resource list", "share list", "broadcast list", "schedule list", "device exec"}
            Assert.True(RemoteCommandAnswers.IsBlockedWhenElevated(blocked), blocked)
        Next

        Dim grantLookup As Func(Of String, String) = Function(v) If(v = "share list", "ask", If(v = "quit", "no-access", "always"))
        Dim nonElevatedLookup As Func(Of String, String) = RemoteCommandAnswers.ApplyElevationPolicy(grantLookup, isElevated:=False)
        Assert.Equal("always", nonElevatedLookup("status"))
        Assert.Equal("ask", nonElevatedLookup("share list"))
        Assert.Equal("no-access", nonElevatedLookup("quit"))

        Dim shareElevated As AppCommandManifest = RemoteVerbCatalogue.RemoteManifest(
            ShareManagerCommandTable.Build(),
            accessOf:=RemoteCommandAnswers.ApplyElevationPolicy(Function(v) "always", isElevated:=True))
        For Each spec As AppManifestCommand In shareElevated.Commands
            Dim expected As String = If(RemoteCommandAnswers.IsBlockedWhenElevated(spec.Name), "no-access", "always")
            Assert.Equal(expected, spec.Remote.Access)
        Next
        Assert.Equal("no-access", shareElevated.Find("status").Remote.Access)
        Assert.Equal("no-access", shareElevated.Find("exchange status").Remote.Access)
        Assert.Equal("no-access", shareElevated.Find("device exec").Remote.Access)
        Assert.Equal("always", shareElevated.Find("commands").Remote.Access)
        Assert.Equal("always", shareElevated.Find("version").Remote.Access)
        Assert.Equal("always", shareElevated.Find("device status").Remote.Access)

        Dim viewerElevated As AppCommandManifest = RemoteVerbCatalogue.RemoteManifest(
            ViewerCommandTable.Build(),
            accessOf:=RemoteCommandAnswers.ApplyElevationPolicy(Function(v) "always", isElevated:=True))
        For Each spec As AppManifestCommand In viewerElevated.Commands
            Dim expected As String = If(RemoteCommandAnswers.IsBlockedWhenElevated(spec.Name), "no-access", "always")
            Assert.Equal(expected, spec.Remote.Access)
        Next
        Assert.Equal("no-access", viewerElevated.Find("status").Remote.Access)
        Assert.Equal("no-access", viewerElevated.Find("open").Remote.Access)
        Assert.Equal("no-access", viewerElevated.Find("resource list").Remote.Access)
        Assert.Equal("always", viewerElevated.Find("device status").Remote.Access)
    End Sub

    ' --- ViewerExchangeObserve safe observation payloads ---------------------------------------------

    <Fact>
    Public Sub ViewerExchangeObserve_exchange_status_and_resource_list_omit_secrets_and_emit_rule_29_fields()
        Dim sinceUtc As New DateTimeOffset(2026, 12, 13, 14, 2, 11, TimeSpan.Zero)
        Dim configured As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(
            2, 1, listening:=True, running:=True, server:="exchange.example.net:9443", connectedSinceUtc:=sinceUtc, receivingBroadcast:=True)
        Assert.True(AppCommandsProtocol.GetBool(configured, "accountConfigured", False))
        Assert.Equal(2, AppCommandsProtocol.GetInt(configured, "entryCount", 0))
        Assert.Equal(1, AppCommandsProtocol.GetInt(configured, "onlineCount", 0))
        Assert.Equal("online", AppCommandsProtocol.GetString(configured, "state"))
        Assert.True(AppCommandsProtocol.GetBool(configured, "listening", False))
        Assert.True(AppCommandsProtocol.GetBool(configured, "connected", False))
        Assert.Equal("exchange.example.net:9443", AppCommandsProtocol.GetString(configured, "server"))
        Assert.Equal("2026-12-13T14:02:11Z", AppCommandsProtocol.GetString(configured, "since"))
        Assert.Equal("commands,receive", AppCommandsProtocol.GetString(configured, "functions"))

        Dim empty As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(0, 0, listening:=False, running:=True)
        Assert.False(AppCommandsProtocol.GetBool(empty, "accountConfigured", True))
        Assert.Equal("not-configured", AppCommandsProtocol.GetString(empty, "state"))
        Assert.False(AppCommandsProtocol.GetBool(empty, "connected", True))
        Assert.Equal("", AppCommandsProtocol.GetString(empty, "server"))
        Assert.Equal("", AppCommandsProtocol.GetString(empty, "since"))
        Assert.Equal("", AppCommandsProtocol.GetString(empty, "functions"))

        Dim resData As AppJsonValue = ViewerExchangeObserve.ResourceListData({
            New ViewerResourceSummary With {.Id = "res-1", .Name = "NAS Photos", .Kind = "sftp", .Origin = "manual", .IsReadOnly = True}})
        Dim json As String = AppCommandsProtocol.ToJsonLine(resData)
        Assert.Contains("""id"":""res-1""", json)
        Assert.Contains("""name"":""NAS Photos""", json)
        Assert.Contains("""kind"":""sftp""", json)
        Assert.Contains("""readOnly"":true", json)
        Assert.DoesNotContain("host", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("fingerprint", json, StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub ViewerExchangeObserve_exchange_status_picks_matching_or_first_live_session_and_handles_offline_stopped_and_ipv6()
        Dim t1 As New DateTimeOffset(2026, 12, 13, 14, 0, 0, TimeSpan.Zero)
        Dim t2 As New DateTimeOffset(2026, 12, 13, 15, 30, 0, TimeSpan.FromHours(2))
        Dim entries As IReadOnlyList(Of ViewerExchangeSessionSnapshot) = {
            New ViewerExchangeSessionSnapshot("e-off", "offline.example.net:9443", isOnline:=False),
            New ViewerExchangeSessionSnapshot("e-1", "first.example.net:9443", isOnline:=True, connectedSinceUtc:=t1),
            New ViewerExchangeSessionSnapshot("e-2", "[2001:db8::2]:9443", isOnline:=True, connectedSinceUtc:=t2)
        }

        ' Without preferredEntryId: first live session in account order supplies both server and since.
        Dim firstLive As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(entries, listening:=True, running:=True)
        Assert.True(AppCommandsProtocol.GetBool(firstLive, "connected", False))
        Assert.Equal("online", AppCommandsProtocol.GetString(firstLive, "state"))
        Assert.Equal(3, AppCommandsProtocol.GetInt(firstLive, "entryCount", 0))
        Assert.Equal(2, AppCommandsProtocol.GetInt(firstLive, "onlineCount", 0))
        Assert.Equal("first.example.net:9443", AppCommandsProtocol.GetString(firstLive, "server"))
        Assert.Equal("2026-12-13T14:00:00Z", AppCommandsProtocol.GetString(firstLive, "since"))
        Assert.Equal("commands", AppCommandsProtocol.GetString(firstLive, "functions"))

        ' With preferredEntryId pointing at a live session: both server and since come from that session.
        Dim preferred As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(entries, listening:=False, running:=True, preferredEntryId:="e-2")
        Assert.True(AppCommandsProtocol.GetBool(preferred, "connected", False))
        Assert.Equal("[2001:db8::2]:9443", AppCommandsProtocol.GetString(preferred, "server"))
        Assert.Equal("2026-12-13T13:30:00Z", AppCommandsProtocol.GetString(preferred, "since"))
        Assert.Equal("", AppCommandsProtocol.GetString(preferred, "functions"))

        ' With preferredEntryId pointing at an offline entry while others are live: falls back to first live.
        Dim fallbackLive As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(entries, listening:=True, running:=True, preferredEntryId:="e-off")
        Assert.True(AppCommandsProtocol.GetBool(fallbackLive, "connected", False))
        Assert.Equal("first.example.net:9443", AppCommandsProtocol.GetString(fallbackLive, "server"))
        Assert.Equal("2026-12-13T14:00:00Z", AppCommandsProtocol.GetString(fallbackLive, "since"))

        ' When no session is live (running): offline, connected=false, since="", server=first configured.
        Dim offlineEntries As IReadOnlyList(Of ViewerExchangeSessionSnapshot) = {
            New ViewerExchangeSessionSnapshot("e-off", "offline.example.net:9443", isOnline:=False, connectedSinceUtc:=t1)
        }
        Dim offline As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(offlineEntries, listening:=True, running:=True)
        Assert.False(AppCommandsProtocol.GetBool(offline, "connected", True))
        Assert.Equal("offline", AppCommandsProtocol.GetString(offline, "state"))
        Assert.Equal("offline.example.net:9443", AppCommandsProtocol.GetString(offline, "server"))
        Assert.Equal("", AppCommandsProtocol.GetString(offline, "since"))
        Assert.Equal("commands", AppCommandsProtocol.GetString(offline, "functions"))

        ' When viewer is not running (one-shot): stopped, connected=false, onlineCount=0, since="", receive omitted.
        Dim stopped As AppJsonValue = ViewerExchangeObserve.ExchangeStatusData(entries, listening:=True, running:=False, receivingBroadcast:=True)
        Assert.False(AppCommandsProtocol.GetBool(stopped, "connected", True))
        Assert.Equal("stopped", AppCommandsProtocol.GetString(stopped, "state"))
        Assert.Equal(0, AppCommandsProtocol.GetInt(stopped, "onlineCount", -1))
        Assert.Equal("offline.example.net:9443", AppCommandsProtocol.GetString(stopped, "server"))
        Assert.Equal("", AppCommandsProtocol.GetString(stopped, "since"))
        Assert.Equal("commands", AppCommandsProtocol.GetString(stopped, "functions"))
    End Sub

    ' --- First-sign-in onboarding & one-time new-device offer ----------------------------------------

    <Fact>
    Public Sub FirstSignIn_NotNow_keeps_switch_off_and_never_reprompts()
        Dim onboarding As New MemoryOnboardingStore()
        Dim sw As ExchangeRegistryCommandSwitch = OffSwitch()
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off
        Dim dev1 As New ExternalControlController("dev-1", "kem-1", "Phone")

        Assert.True(ExternalControlFirstSignIn.ShouldAskFirstSignIn(onboarding, sw.IsOn))
        Dim turnedOn As Boolean = ExternalControlFirstSignIn.ApplyFirstSignInAnswer(
            accepted:=False,
            commandSwitch:=sw,
            updateSettings:=Function(edit)
                                settings = edit(settings)
                                Return True
                            End Function,
            entryId:="entry-1",
            controllers:={dev1},
            store:=onboarding)

        Assert.False(turnedOn)
        Assert.False(sw.IsOn)
        Assert.True(onboarding.State.Asked)
        Assert.False(onboarding.State.PendingInitialTick)
        Assert.Null(settings.Controller("entry-1", "dev-1"))
        Assert.False(ExternalControlFirstSignIn.ShouldAskFirstSignIn(onboarding, sw.IsOn))
    End Sub

    <Fact>
    Public Sub FirstSignIn_Yes_ticks_initial_cohort_safe_always_and_new_devices_offer_once()
        Dim onboarding As New MemoryOnboardingStore()
        Dim sw As ExchangeRegistryCommandSwitch = OffSwitch()
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off
        Dim dev1 As New ExternalControlController("dev-1", "kem-1", "Laptop")
        Dim dev2 As New ExternalControlController("dev-2", "kem-2", "Phone")

        Dim turnedOn As Boolean = ExternalControlFirstSignIn.ApplyFirstSignInAnswer(
            accepted:=True,
            commandSwitch:=sw,
            updateSettings:=Function(edit)
                                settings = edit(settings)
                                Return True
                            End Function,
            entryId:="entry-1",
            controllers:={dev1},
            store:=onboarding)

        Assert.True(turnedOn)
        Assert.True(sw.IsOn)
        Assert.True(onboarding.State.Asked)
        Assert.False(onboarding.State.PendingInitialTick)

        Dim g1 As RemoteControlGrant = settings.Controller("entry-1", "dev-1")
        Assert.NotNull(g1)
        Assert.True(g1.IsGranted(RemoteControlRisk.Safe))
        Assert.Equal(RemoteControlConsent.Always, g1.ConsentFor(RemoteControlRisk.Safe))
        Assert.False(g1.IsGranted(RemoteControlRisk.ReadsUserData))
        Assert.False(g1.IsGranted(RemoteControlRisk.WritesUserData))

        ' Newly joined device is offered once without auto-ticking.
        Dim joined1 As IReadOnlyList(Of ExternalControlController) = ExternalControlFirstSignIn.ProcessDirectorySnapshot(
            onboarding, sw.IsOn, settings,
            Function(edit)
                settings = edit(settings)
                Return True
            End Function,
            "entry-1", {dev1, dev2})
        Assert.Single(joined1)
        Assert.Equal("dev-2", joined1(0).DeviceId)
        Assert.Null(settings.Controller("entry-1", "dev-2"))

        ' Re-reading the directory never offers dev-2 again.
        Dim joined2 As IReadOnlyList(Of ExternalControlController) = ExternalControlFirstSignIn.ProcessDirectorySnapshot(
            onboarding, sw.IsOn, settings,
            Function(edit)
                settings = edit(settings)
                Return True
            End Function,
            "entry-1", {dev1, dev2})
        Assert.Empty(joined2)

        ' Accepting the new-device prompt ticks dev-2 with safe + always.
        Assert.True(ExternalControlFirstSignIn.ApplyNewDeviceAnswer(
            accepted:=True,
            updateSettings:=Function(edit)
                                settings = edit(settings)
                                Return True
                            End Function,
            entryId:="entry-1",
            device:=dev2))
        Dim g2 As RemoteControlGrant = settings.Controller("entry-1", "dev-2")
        Assert.NotNull(g2)
        Assert.True(g2.IsGranted(RemoteControlRisk.Safe))
        Assert.Equal(RemoteControlConsent.Always, g2.ConsentFor(RemoteControlRisk.Safe))
    End Sub

    <Fact>
    Public Sub FirstSignIn_Yes_with_empty_directory_defers_initial_tick_until_directory_arrives()
        Dim onboarding As New MemoryOnboardingStore()
        Dim sw As ExchangeRegistryCommandSwitch = OffSwitch()
        Dim settings As RemoteControlSettings = RemoteControlSettings.Off
        Dim dev1 As New ExternalControlController("dev-1", "kem-1", "Phone")

        ExternalControlFirstSignIn.ApplyFirstSignInAnswer(
            accepted:=True,
            commandSwitch:=sw,
            updateSettings:=Function(edit)
                                settings = edit(settings)
                                Return True
                            End Function,
            entryId:="entry-1",
            controllers:=Array.Empty(Of ExternalControlController)(),
            store:=onboarding)
        Assert.True(onboarding.State.PendingInitialTick)

        Dim joined As IReadOnlyList(Of ExternalControlController) = ExternalControlFirstSignIn.ProcessDirectorySnapshot(
            onboarding, sw.IsOn, settings,
            Function(edit)
                settings = edit(settings)
                Return True
            End Function,
            "entry-1", {dev1})
        Assert.Empty(joined)
        Assert.False(onboarding.State.PendingInitialTick)
        Assert.NotNull(settings.Controller("entry-1", "dev-1"))
    End Sub

    <Fact>
    Public Sub ExternalControlOnboardingFile_is_dormant_until_saved_and_roundtrips()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-onboarding-" & Guid.NewGuid().ToString("N"))
        Try
            Dim fileStore As New ExternalControlOnboardingFile(dir)
            Dim initial As ExternalControlOnboardingState = fileStore.Load()
            Assert.False(initial.Asked)
            Assert.False(Directory.Exists(dir))

            Assert.True(fileStore.Save(New ExternalControlOnboardingState(True, True, {"d-1", "d-2"})))
            Dim loaded As ExternalControlOnboardingState = fileStore.Load()
            Assert.True(loaded.Asked)
            Assert.True(loaded.PendingInitialTick)
            Assert.Equal({"d-1", "d-2"}, loaded.SeenDeviceIds.ToArray())

            ExternalControlOnboardingFile.DeleteIfExists(dir)
            Assert.False(File.Exists(fileStore.FilePath))
        Finally
            If Directory.Exists(dir) Then Directory.Delete(dir, recursive:=True)
        End Try
    End Sub

    ' --- Localized verb label resolution -------------------------------------------------------------

    <Fact>
    Public Sub VerbLabel_prefers_localized_controller_words_then_summary_then_raw_name()
        Dim summaryOf As Func(Of String, String) =
            Function(v) If(String.Equals(v, "status", StringComparison.Ordinal), "program status", v)

        Assert.Equal("program status", ExternalControlModel.VerbLabel("status", "Target status summary", summaryOf))
        Assert.Equal("Target unknown summary", ExternalControlModel.VerbLabel("future verb", "Target unknown summary", summaryOf))
        Assert.Equal("future verb", ExternalControlModel.VerbLabel("future verb", "", summaryOf))
    End Sub

End Class
#End If
