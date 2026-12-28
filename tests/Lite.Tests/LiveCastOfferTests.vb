#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports Xunit

''' <summary>
''' FMSWIN-0884: pure unit tests for local-pipe cast-offer metadata (<see cref="ExchangeCastOffer"/>)
''' and viewer wiring invariants in <c>Main_Form.LiveBroadcast.vb</c>.
''' </summary>
Public Class LiveCastOfferTests

    Private Const SampleBroadcast As String =
        "{""broadcastId"":""abcdefghijklmnopqrstuA"",""deviceId"":""source-pc-id"",""mode"":""VIDEO_AUDIO"",""title"":""Living room"",""descriptor"":{""schemaVersion"":1,""url"":""http://192.168.1.10:8768/live"",""mode"":""VIDEO_AUDIO"",""title"":""Kitchen""}}"

    <Fact>
    Public Sub BuildLocalMetaJson_And_TryParse_RoundTrip_Metadata_And_Broadcast()
        Dim payload As String = ExchangeCastOffer.BuildLocalMetaJson(SampleBroadcast, "phone-dev-id", "Pixel 9", 54321L)
        Dim offer As ExchangeCastOffer = Nothing

        Assert.True(ExchangeCastOffer.TryParse(payload, offer))
        Assert.NotNull(offer)
        Assert.False(offer.IsStop)
        Assert.NotNull(offer.Record)
        Assert.Equal("abcdefghijklmnopqrstuA", offer.Record.BroadcastId)
        Assert.Equal("Living room", offer.Record.Title)
        Assert.Equal("phone-dev-id", offer.FromDeviceId)
        Assert.Equal("Pixel 9", offer.FromDeviceName)
        Assert.Equal(54321, offer.RemainingMs)
        Assert.Equal("ExchangeCastOffer", offer.ToString())
    End Sub

    <Fact>
    Public Sub TryParse_Reads_Legacy_Bare_Broadcast_Record_With_Default_Timeout()
        Dim offer As ExchangeCastOffer = Nothing

        Assert.True(ExchangeCastOffer.TryParse(SampleBroadcast, offer))
        Assert.NotNull(offer)
        Assert.False(offer.IsStop)
        Assert.Equal("abcdefghijklmnopqrstuA", offer.Record.BroadcastId)
        Assert.Equal("source-pc-id", offer.FromDeviceId)
        Assert.Equal("", offer.FromDeviceName)
        Assert.Null(offer.RemainingMs)
        Assert.Equal(ExchangeCastOffer.DefaultPromptTimeoutMs, ExchangeCastOffer.ResolveTimeoutMs(offer.RemainingMs))
    End Sub

    <Fact>
    Public Sub TryParse_Reads_StopBroadcastId_Notification()
        Dim offer As ExchangeCastOffer = Nothing

        Assert.True(ExchangeCastOffer.TryParse("{""stopBroadcastId"":""abcdefghijklmnopqrstuA""}", offer))
        Assert.NotNull(offer)
        Assert.True(offer.IsStop)
        Assert.Equal("abcdefghijklmnopqrstuA", offer.StopBroadcastId)
        Assert.Null(offer.Record)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("null")>
    <InlineData("not-json")>
    <InlineData("[]")>
    <InlineData("{}")>
    <InlineData("{""broadcast"":null}")>
    <InlineData("{""stopBroadcastId"":""""}")>
    Public Sub TryParse_Refuses_Empty_Null_And_Malformed_Payloads(raw As String)
        Dim offer As ExchangeCastOffer = Nothing
        Assert.False(ExchangeCastOffer.TryParse(raw, offer))
        Assert.Null(offer)
    End Sub

    <Fact>
    Public Sub ResolveDeviceName_Finds_Matching_Device_And_Never_Returns_Raw_Id()
        Dim devices As New List(Of ExchangeDeviceRecord) From {
            New ExchangeDeviceRecord("{}", "dev-phone-123456789012", "  Pixel 9  ", "fms-a", "1.0", "android", Array.Empty(Of String)(), "online", ""),
            New ExchangeDeviceRecord("{}", "dev-unnamed-1234567890", "   ", "fms-a", "1.0", "android", Array.Empty(Of String)(), "online", "")}

        Assert.Equal("Pixel 9", ExchangeCastOffer.ResolveDeviceName(devices, "dev-phone-123456789012"))
        Assert.Equal("", ExchangeCastOffer.ResolveDeviceName(devices, "dev-unnamed-1234567890"))
        Assert.Equal("", ExchangeCastOffer.ResolveDeviceName(devices, "dev-unknown-9999999999"))
        Assert.Equal("", ExchangeCastOffer.ResolveDeviceName(Nothing, "dev-phone-123456789012"))
    End Sub

    <Fact>
    Public Sub ResolveBroadcastTitle_Prefers_Descriptor_Title_Then_Record_Title()
        Assert.Equal("Kitchen", ExchangeCastOffer.ResolveBroadcastTitle("  Kitchen ", "Living room"))
        Assert.Equal("Living room", ExchangeCastOffer.ResolveBroadcastTitle("   ", "  Living room  "))
        Assert.Equal("", ExchangeCastOffer.ResolveBroadcastTitle(Nothing, "   "))
    End Sub

    <Fact>
    Public Sub ResolveTimeoutMs_Defaults_And_Clamps_To_Sixty_Seconds()
        Assert.Equal(60000, ExchangeCastOffer.ResolveTimeoutMs(Nothing))
        Assert.Equal(60000, ExchangeCastOffer.ResolveTimeoutMs(0))
        Assert.Equal(60000, ExchangeCastOffer.ResolveTimeoutMs(-100))
        Assert.Equal(42500, ExchangeCastOffer.ResolveTimeoutMs(42500))
        Assert.Equal(60000, ExchangeCastOffer.ResolveTimeoutMs(120000))
    End Sub

    <Fact>
    Public Sub Viewer_PollCastOffer_Wires_Metadata_AlwaysAccept_And_Timeout_Reason()
        Dim main As String = File.ReadAllText(Path.Combine(ExchangeWireTestKit.RepoRoot(), "src", "Main_Form.LiveBroadcast.vb"))
        Assert.Contains("o(""includeMeta"") = True", main, StringComparison.Ordinal)
        Assert.Contains("ExchangeCastOffer.TryParse(", main, StringComparison.Ordinal)
        Assert.Contains("LiveCastDialogs.AskIncoming(", main, StringComparison.Ordinal)
        Assert.Contains("prefs.AutoAcceptLiveCast = True", main, StringComparison.Ordinal)
        Assert.Contains("prefs.Save()", main, StringComparison.Ordinal)
        Assert.Contains("If(timedOut, ""timeout"", ""declined"")", main, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub Viewer_PollCastOffer_Brings_Viewer_And_Prompt_To_Foreground_Before_Asking()
        Dim root As String = ExchangeWireTestKit.RepoRoot()
        Dim main As String = File.ReadAllText(Path.Combine(root, "src", "Main_Form.LiveBroadcast.vb"))
        Dim callAt As Integer = main.IndexOf("BringToForegroundForIncomingCast()", StringComparison.Ordinal)
        Dim askAt As Integer = main.IndexOf("LiveCastDialogs.AskIncoming(", StringComparison.Ordinal)
        Assert.True(callAt >= 0 AndAlso askAt > callAt, "BringToForegroundForIncomingCast must run before AskIncoming")
        Assert.Contains("KitDialogHost.BringHandleToForeground(Me.Handle, keepTopMost:=Me.TopMost)", main, StringComparison.Ordinal)
        Assert.Contains("SyncPinnedWindowsWithViewer()", main, StringComparison.Ordinal)

        Dim dialog As String = File.ReadAllText(Path.Combine(root, "src", "Ui", "Viewer", "Dialogs", "LiveCastDialogs.vb"))
        Assert.Contains("KitDialogHost.ShowWithTimeout(", dialog, StringComparison.Ordinal)
        Assert.Contains("bringToForeground:=True", dialog, StringComparison.Ordinal)

        Dim host As String = File.ReadAllText(Path.Combine(root, "src", "UiKitHost", "KitDialogHost.vb"))
        Assert.Contains("Friend Shared Sub BringHandleToForeground(", host, StringComparison.Ordinal)
        Assert.Contains("Friend Shared Sub RaiseHandleInZOrder(", host, StringComparison.Ordinal)
        Assert.Contains("Friend Shared Sub ResolveForegroundPulse(", host, StringComparison.Ordinal)
        Assert.Contains("DispatcherPriority.Loaded, raiseDialog", host, StringComparison.Ordinal)
    End Sub

End Class
#End If
