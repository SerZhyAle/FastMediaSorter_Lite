Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class LiveCastFlowTests

    <Fact>
    Public Sub CastAnswerTimeout_honors_60s_server_window()
        Assert.True(LiveCastFlow.CastAnswerTimeout >= TimeSpan.FromSeconds(60))
        Assert.True(LiveCastFlow.CastAnswerTimeout <= TimeSpan.FromSeconds(90))
    End Sub

    <Fact>
    Public Sub ExtractDescriptorJson_reads_nested_descriptor_object()
        Dim raw As String = "{""broadcastId"":""b1"",""deviceId"":""d1"",""mode"":""VIDEO_AUDIO"",""descriptor"":{""schemaVersion"":1,""endpoints"":[{""transport"":""RELAY"",""url"":""https://example.net/r""}]}}"
        Dim desc As String = LiveCastFlow.ExtractDescriptorJson(raw)
        Assert.Contains("""endpoints""", desc, StringComparison.Ordinal)
        Assert.Contains("""RELAY""", desc, StringComparison.Ordinal)
        Assert.Equal("", LiveCastFlow.ExtractDescriptorJson("{""broadcastId"":""b1""}"))
        Assert.Equal("", LiveCastFlow.ExtractDescriptorJson("not-json"))
    End Sub

    <Fact>
    Public Sub BuildBroadcastTargets_includes_own_and_third_party_broadcasts_deduped()
        Dim devices As New List(Of ExchangeDeviceRecord) From {
            New ExchangeDeviceRecord("{}", "dev-mark", "MARK", "streams-win", "26.12", "windows", New String() {"broadcaster"}, "online", "2026-12-16T10:00:00Z")
        }
        Dim bOwnDup As New ExchangeBroadcastRecord("{""broadcastId"":""bc-own"",""deviceId"":""dev-pc"",""mode"":""AUDIO_ONLY"",""title"":""Mic""}", "bc-own", "dev-pc", "AUDIO_ONLY", "Mic")
        Dim bMark As New ExchangeBroadcastRecord("{""broadcastId"":""bc-mark"",""deviceId"":""dev-mark"",""mode"":""VIDEO_AUDIO"",""title"":""Screen"",""descriptor"":{""endpoints"":[{""transport"":""RELAY""}]}}", "bc-mark", "dev-mark", "VIDEO_AUDIO", "Screen")
        Dim snapshot As New ExchangeDirectorySnapshot(1, devices, New List(Of ExchangeResourceRecord)(), New List(Of ExchangeBroadcastRecord) From {bOwnDup, bMark})
        Dim ownState As New LiveProducerState With {.Running = True, .BroadcastId = "bc-own", .Mode = "AUDIO_ONLY", .SourceName = "Mic"}

        Dim targets As List(Of LiveCastTarget) = LiveCastFlow.BuildBroadcastTargets(snapshot, "dev-pc", ownState)
        Assert.Equal(2, targets.Count)
        Assert.True(targets(0).IsOwn)
        Assert.Equal("bc-own", targets(0).BroadcastId)
        Assert.Equal("fms-windows", targets(0).Product)
        Assert.False(targets(1).IsOwn)
        Assert.Equal("bc-mark", targets(1).BroadcastId)
        Assert.Equal("MARK", targets(1).DeviceName)
        Assert.Equal("streams-win", targets(1).Product)
        Assert.Equal("Screen", targets(1).Title)
        Assert.Contains("""RELAY""", targets(1).DescriptorJson, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub FilterCastCandidates_honors_item_E_plays_and_falls_back_to_modes_transports()
        Dim phonePlaysAudioOnly As New ExchangeDeviceRecord(
            "{""deviceId"":""dev-phone"",""receiver"":{""modes"":[""AUDIO_ONLY"",""VIDEO_AUDIO""],""transports"":[""HTTP"",""RELAY""],""plays"":[{""mode"":""AUDIO_ONLY"",""transport"":""RELAY""}]}}",
            "dev-phone", "Pixel 8", "fms-android", "1.0", "android", New String() {"receiver"}, "online", "2026-12-16T10:00:00Z")
        Dim legacyTablet As New ExchangeDeviceRecord(
            "{""deviceId"":""dev-tab"",""receiver"":{""modes"":[""VIDEO_AUDIO""],""transports"":[""RELAY""]}}",
            "dev-tab", "Galaxy Tab", "fms-android", "1.0", "android", New String() {"receiver"}, "online", "2026-12-16T10:00:00Z")
        Dim offlinePhone As New ExchangeDeviceRecord(
            "{""deviceId"":""dev-off"",""receiver"":{""modes"":[""AUDIO_ONLY""],""transports"":[""RELAY""]}}",
            "dev-off", "Old Phone", "fms-android", "1.0", "android", New String() {"receiver"}, "offline", "2026-12-16T10:00:00Z")
        Dim devices As New List(Of ExchangeDeviceRecord) From {phonePlaysAudioOnly, legacyTablet, offlinePhone}

        Dim audioDesc As String = "{""endpoints"":[{""transport"":""RELAY""}]}"
        Dim audioMatches As List(Of ExchangeDeviceRecord) = ExchangeDeviceAgent.FilterCastCandidates(devices, "AUDIO_ONLY", audioDesc)
        Assert.Single(audioMatches)
        Assert.Equal("dev-phone", audioMatches(0).DeviceId)

        Dim videoMatches As List(Of ExchangeDeviceRecord) = ExchangeDeviceAgent.FilterCastCandidates(devices, "VIDEO_AUDIO", audioDesc)
        Assert.Single(videoMatches)
        Assert.Equal("dev-tab", videoMatches(0).DeviceId)
    End Sub

    <Fact>
    Public Async Function StartCoreAsync_sets_cast_state_on_accept_and_clears_on_stop_or_reconcile() As Task
        Dim state As LiveSessionState = LiveSessionState.ForTest()
        Dim changed As Integer = 0
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim res As LiveCastResult = Await LiveCastFlow.StartCoreAsync(
                Function(bId, rId, ct) Task.FromResult(Tuple.Create(True, "")),
                state,
                Sub() changed += 1,
                "bc-mark",
                "dev-phone",
                "Pixel 8",
                TimeSpan.FromSeconds(65),
                CancellationToken.None)
            Assert.True(res.Ok)
            Assert.Equal("Playing on: Pixel 8", res.Sentence)
            Assert.Equal("bc-mark", state.CastBroadcastId)
            Assert.Equal("dev-phone", state.CastReceiverId)
            Assert.Equal("Pixel 8", state.CastReceiverName)
            Assert.Equal(1, changed)

            ' Reconcile keeps active cast when broadcast still listed, clears when removed.
            Dim present As New ExchangeDirectorySnapshot(2, New List(Of ExchangeDeviceRecord)(), New List(Of ExchangeResourceRecord)(),
                New List(Of ExchangeBroadcastRecord) From {New ExchangeBroadcastRecord("{}", "bc-mark", "dev-mark", "AUDIO_ONLY", "Radio")})
            Assert.False(LiveCastFlow.ReconcileWithDirectory(present, "", state, Sub() changed += 1))
            Assert.Equal("dev-phone", state.CastReceiverId)

            Dim gone As New ExchangeDirectorySnapshot(3, New List(Of ExchangeDeviceRecord)(), New List(Of ExchangeResourceRecord)(), New List(Of ExchangeBroadcastRecord)())
            Assert.True(LiveCastFlow.ReconcileWithDirectory(gone, "", state, Sub() changed += 1))
            Assert.Equal("", state.CastBroadcastId)
            Assert.Equal("", state.CastReceiverId)
            Assert.Equal("", state.CastReceiverName)
            Assert.Equal(2, changed)

            ' ClearIfStopped matches broadcast and clears state.
            state.CastBroadcastId = "bc-2"
            state.CastReceiverId = "dev-phone"
            state.CastReceiverName = "Pixel 8"
            Assert.False(LiveCastFlow.ClearIfStopped("bc-other", "dev-phone", state, Sub() changed += 1))
            Assert.True(LiveCastFlow.ClearIfStopped("bc-2", "dev-phone", state, Sub() changed += 1))
            Assert.Equal("", state.CastReceiverId)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Async Function StartCoreAsync_maps_item_CZ_cast_and_wire_refusals_and_handles_user_cancel() As Task
        Dim state As LiveSessionState = LiveSessionState.ForTest()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim cases As (Reason As String, Expected As String)() = {
                ("declined", "The other device did not accept the cast."),
                ("unsupported", "The other device cannot play this kind of broadcast."),
                ("unavailable", "The device or the server is not available right now."),
                ("timeout", "The other device did not answer in time."),
                ("not-permitted", "A guest account cannot do this. If you need it, ask for an invitation of the kind ""own device or family"".")
            }
            For Each c In cases
                Dim res As LiveCastResult = Await LiveCastFlow.StartCoreAsync(
                    Function(bId, rId, ct) Task.FromResult(Tuple.Create(False, c.Reason)),
                    state,
                    Sub()
                    End Sub,
                    "bc-1",
                    "dev-1",
                    "Phone",
                    TimeSpan.FromSeconds(65),
                    CancellationToken.None)
                Assert.False(res.Ok)
                Assert.Equal(c.Expected, res.Sentence)
            Next

            Using userCts As New CancellationTokenSource()
                userCts.Cancel()
                Dim cancelled As LiveCastResult = Await LiveCastFlow.StartCoreAsync(
                    Function(bId, rId, ct) Task.FromResult(Tuple.Create(False, "timeout")),
                    state,
                    Sub()
                    End Sub,
                    "bc-1",
                    "dev-1",
                    "Phone",
                    TimeSpan.FromSeconds(65),
                    userCts.Token)
                Assert.False(cancelled.Ok)
                Assert.Equal("", cancelled.Sentence)
            End Using
        Finally
            Localization.CurrentCode = saved
        End Try
    End Function

    <Fact>
    Public Sub Live_cast_new_strings_are_translated_in_all_13_languages()
        Dim keys As String() = {
            "Показывает вашу трансляцию или трансляцию другого устройства учётной записи на выбранном устройстве.",
            "Нет активных трансляций в учётной записи.",
            "В учётной записи есть активные трансляции. Вы можете воспроизвести их на другом устройстве.",
            "Выбрать трансляцию..",
            "Видео и звук",
            "Видео без звука"
        }
        Dim saved As String = Localization.CurrentCode
        Try
            Assert.Equal(13, Localization.Codes.Length)
            For Each key As String In keys
                Dim values As New HashSet(Of String)(StringComparer.Ordinal)
                For Each code As String In Localization.Codes
                    Localization.CurrentCode = code
                    Dim text As String = Localization.T(key)
                    Assert.False(String.IsNullOrWhiteSpace(text), code & ": " & key)
                    Assert.DoesNotContain("...", text)
                    If code <> "ru" Then Assert.NotEqual(key, text)
                    Assert.True(values.Add(text), code & ": duplicate translation for " & key)
                Next
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

End Class
