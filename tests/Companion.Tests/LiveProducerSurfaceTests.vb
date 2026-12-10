Option Strict On
Imports System.Threading
Imports FastMediaSorterCompanion

Imports System.IO
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>
''' Ticket 204 section 3 item 3's promised surface-reachability cases, landing with ticket 199's
''' first surfaces (the LiveBroadcastGateGuardTests header says so): while the gate is shut no surface
''' of the live-broadcast producer is reachable - the tray item is not shown, the window is never
''' opened by the program, and nothing the window does starts a listener, a process or a capture
''' before the user's explicit act. The gate is 199 section 6 rule 6 (Q199-5): separate from the
''' exchange's <c>ExchangeFeatures.Offered</c>.
''' </summary>
Public Class LiveProducerSurfaceTests

    Private Shared Function RepoRoot() As String
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Throw New InvalidOperationException("repository root not found above " & AppContext.BaseDirectory)
    End Function

    Private Shared Function Read(relative As String) As String
        Return File.ReadAllText(Path.Combine(RepoRoot(), relative))
    End Function

    <Fact>
    Public Sub The_tray_item_exists_only_behind_the_gate()
        ' The tray item's visibility is decided on Opening from LiveBroadcastHost.Offered, which is
        ' the gate (the constant or the developer switch) and nothing else.
        Dim source As String = Read(Path.Combine("src", "FastMediaSorterCompanion", "TrayContext.vb"))
        Assert.Contains("LiveBroadcastHost.Offered()", source)
        Assert.DoesNotContain("miLive.Visible = True", source)
        Assert.DoesNotContain("Row(menu, ""trayLive"").Visible = True", source)
    End Sub

    <Fact>
    Public Sub Offered_is_the_gate_and_nothing_else()
        ' Not the exchange's gate, not the share's, not the worker's: 199 section 6 rule 6 (Q199-5).
        Dim source As String = Read(Path.Combine("src", "FastMediaSorterCompanion", "Core", "LiveBroadcastHost.vb"))
        Assert.Contains("Return InstallComponentSelection.Current.Sharing AndAlso LiveBroadcastFeatures.IsEnabled()", source)
        Assert.Equal(InstallComponentSelection.Current.Sharing AndAlso LiveBroadcastFeatures.Offered, LiveBroadcastHost.Offered())
    End Sub

    <Fact>
    Public Sub The_controller_refuses_a_start_while_the_gate_is_shut()
        ' The behavior behind the wiring: the controller's very first check is the injected gate, and
        ' a refused start touches nothing (the Lite.Tests controller suite holds the full table; this
        ' is the Share Manager's own wiring proving the port it wires is the real gate). A machine
        ' with the developer switch on (FMS_LIVE_BROADCAST=1) is a legitimate development machine - the
        ' refusal is then proven by the Lite.Tests suite with its own injected gate, not re-asserted here.
        If LiveBroadcastFeatures.IsEnabled() Then Return
        Dim controller As LiveBroadcastController = LiveBroadcastHost.Controller()
        Dim result As LiveStartResult = controller.Start(New LiveStartRequest With {
            .Kind = LiveProducerSourceKind.Microphone, .Mode = "AUDIO_ONLY", .Title = "gate check"
        })
        Assert.False(result.Ok)
        Assert.Equal(LiveStartRefusal.GateShut, result.Refusal)
        Assert.False(controller.State.Running)
    End Sub

    <Fact>
    Public Sub The_vocabulary_is_never_the_Share_Managers_broadcasts_page()
        ' 172's vocabulary rule: "Live broadcast", never the Share Manager's "Broadcasts for
        ' StreamsPlayer" (016, 159). The two string keys must stay distinct in the tables.
        Dim live As String = Read(Path.Combine("src", "FastMediaSorterCompanion", "Localization", "Localization.LiveBroadcastProducer.vb"))
        Assert.DoesNotContain("Трансляции для StreamsPlayer", live)
        Dim broadcasts As String = Read(Path.Combine("src", "FastMediaSorterCompanion", "Localization", "Localization.Broadcast.vb"))
        Assert.DoesNotContain("Живая трансляция", broadcasts)
    End Sub

    <Fact>
    Public Sub Wasapi_loopback_silence_pacer_computes_bounded_frame_counts()
        ' FMSWIN-0680: idle WASAPI loopback (including RDP Remote Audio) delivers 0 packets;
        ' silence keepalive paces at >= 20 ms and caps bursts at 200 ms.
        Assert.Equal(0, WasapiAudioSource.ComputeSilenceFrames(0, 48000))
        Assert.Equal(0, WasapiAudioSource.ComputeSilenceFrames(19, 48000))
        Assert.Equal(0, WasapiAudioSource.ComputeSilenceFrames(20, 0))
        Assert.Equal(960, WasapiAudioSource.ComputeSilenceFrames(20, 48000))
        Assert.Equal(882, WasapiAudioSource.ComputeSilenceFrames(20, 44100))
        Assert.Equal(9600, WasapiAudioSource.ComputeSilenceFrames(500, 48000))
    End Sub

    <Fact>
    Public Sub Wasapi_loopback_silent_chunk_is_zeroed_pcm_with_zero_peak()
        Assert.Null(WasapiAudioSource.CreateSilentChunk(0, 2))
        Assert.Null(WasapiAudioSource.CreateSilentChunk(960, 0))
        Dim chunk As LivePcmChunk = WasapiAudioSource.CreateSilentChunk(960, 2)
        Assert.NotNull(chunk)
        Assert.Equal(960, chunk.Frames)
        Assert.Equal(0.0, chunk.Peak)
        Assert.Equal(960 * 2 * 2, chunk.Data.Length)
        Assert.All(chunk.Data, Sub(b) Assert.Equal(CByte(0), b))
    End Sub

    <Fact>
    Public Sub Wasapi_capture_client_passes_frame_count_to_ReleaseBuffer()
        ' FMSWIN-0680: IAudioCaptureClient::ReleaseBuffer requires UINT32 NumFramesRead.
        Dim source As String = Read(Path.Combine("src", "FastMediaSorterCompanion", "Core", "WasapiAudioSource.vb"))
        Assert.Contains("Function ReleaseBuffer(numFramesRead As Integer) As Integer", source)
        Assert.Contains("_capture.ReleaseBuffer(frames)", source)
        Assert.DoesNotContain("_capture.ReleaseBuffer()", source)
    End Sub

End Class
