#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit

''' <summary>
''' Ticket L0296, DEVICE-EXCHANGE 1.12 items EN-ER, the client cases 10 to 14 of the amendment's Conformance table: the declared
''' table, the exclusions on both ends (vector 07 spellings and this program's own local-only preferences), groups left out of a
''' save and of a read, a read that changes nothing until the whole payload is understood, and the frames' shape.
''' </summary>
Public Class ExchangeSettingsStandardTests

    ''' <summary>The spellings of vectors/settings-standard-v1/07-local-exclusion-manifest.json, typed from the catalog.</summary>
    Private Shared ReadOnly ManifestExclusions As String() = {
        "device_key", "private_key", "auth_tokens", "passwords", "hardware_paths", "drive_letters", "port_bindings",
        "loopback_ip", "window_bounds", "window_state", "screen_dpi"}

    ''' <summary>This program's own preferences that fall in a category of item EQ: paths, window/display state, history, caches,
    ''' secure-container behaviour, the "asked once" marker and the key its own check box writes.</summary>
    Private Shared ReadOnly OwnExclusions As String() = {
        "DocumentConverterLocation", "VideoFramesFolder", "ChromeRow1Place", "ChromeRow2Place", "ChromeStatusPlace", "ChromePinned",
        "RecipientsOverlayCustomX", "RecipientsOverlayCustomY", "RecipientsOverlayHasCustomPosition", "RecipientsOverlayPosition",
        "RecipientsOverlayWidth", "InterfaceScalePercent", "InterfaceScaleRelativePercent", "FolderZoomHistory",
        "VideoPositionHistory", "DocumentPageHistory", "DecodeCacheMaxMb", "RemoteCacheMaxMb", "ArchiveCacheMaxMb",
        "OcrDiskCacheMaxMb", "RecentFilesLimit", "RecentFoldersLimit", "SecureRememberMinutes", "SecureShowTrueName",
        "AnimatedViaVideoFfmpegAsked", "AllowNewWindows", "AutoAcceptLiveCast", "FileManagerPlaceSorts", "PreloadVideoDriver",
        "BackgroundPreload", "BackgroundPreloadBufferSize"}

    Private Shared Function KeysOf(payload As String) As List(Of String)
        Dim keys As New List(Of String)
        Using doc As JsonDocument = JsonDocument.Parse(payload)
            For Each g As JsonProperty In doc.RootElement.GetProperty("groups").EnumerateObject()
                For Each k As JsonProperty In g.Value.EnumerateObject()
                    keys.Add(k.Name)
                Next
            Next
        End Using
        Return keys
    End Function

    <Fact>
    Public Sub Every_declared_preference_is_a_scalar_property_of_the_model_and_belongs_to_one_group()
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        For Each groupId As String In ExchangeSettingsStandard.Groups
            Assert.Matches("^[a-z][a-z0-9-]{0,31}$", groupId)
            Assert.NotEmpty(ExchangeSettingsStandard.DeclaredIn(groupId))
            For Each name As String In ExchangeSettingsStandard.DeclaredIn(groupId)
                Assert.True(seen.Add(name), "declared twice: " & name)
                Dim prop As Reflection.PropertyInfo = ModernViewerPreferences.WritableProperties().FirstOrDefault(Function(p) p.Name = name)
                Assert.True(prop IsNot Nothing, "not a preference: " & name)
                Assert.Contains(prop.PropertyType, {GetType(Boolean), GetType(Integer), GetType(Long), GetType(Double), GetType(String)})
            Next
        Next
    End Sub

    <Fact>
    Public Sub Case_10_no_exclusion_is_declared_and_none_reaches_a_payload()
        For Each name As String In OwnExclusions
            Assert.True(ModernViewerPreferences.WritableProperties().Any(Function(p) p.Name = name), "the exclusion list names a missing preference: " & name)
            Assert.False(ExchangeSettingsStandard.IsExchangeable(name), name)
        Next
        Dim keys As List(Of String) = KeysOf(ExchangeSettingsStandard.Serialize(New ModernViewerPreferences(), ExchangeSettingsStandard.Groups))
        Assert.NotEmpty(keys)
        For Each spelling As String In ManifestExclusions
            Assert.DoesNotContain(keys, Function(k) k.IndexOf(spelling, StringComparison.OrdinalIgnoreCase) >= 0)
        Next
        For Each name As String In OwnExclusions
            Assert.DoesNotContain(ExchangeSettingsStandard.KeyOf(name), keys)
        Next
        ' an undeclared preference is local-only: every key written is a declared one
        For Each k As String In keys
            Assert.Contains(ExchangeSettingsStandard.Groups.SelectMany(Function(g) ExchangeSettingsStandard.DeclaredIn(g)), Function(n) ExchangeSettingsStandard.KeyOf(n) = k)
        Next
    End Sub

    <Fact>
    Public Sub Case_10_an_inbound_payload_cannot_reach_a_local_only_value()
        Dim current As New ModernViewerPreferences()
        current.DocumentConverterLocation = "C:\Tools\converter"
        current.ChromeRow1Place = "kept"
        current.SecureRememberMinutes = 42
        current.AllowNewWindows = True
        current.FolderZoomHistory = "[]"
        Dim hostile As New StringBuilder("{""version"":1,""groups"":{")
        Dim first As Boolean = True
        For Each groupId As String In ExchangeSettingsStandard.Groups
            If Not first Then hostile.Append(",")
            first = False
            hostile.Append("""" & groupId & """:{")
            hostile.Append(String.Join(",", ManifestExclusions.Select(Function(s) """" & s & """:""x""")))
            hostile.Append(",""documentConverterLocation"":""D:\\evil"",""chromeRow1Place"":""moved"",""secureRememberMinutes"":1,")
            hostile.Append("""allowNewWindows"":false,""folderZoomHistory"":""[1]""}")
        Next
        hostile.Append("}}")
        Dim r As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(current, 1, hostile.ToString(), ExchangeSettingsStandard.Groups)
        Assert.Equal(ExchangeSettingsReadOutcome.Applied, r.Outcome)
        Assert.Equal(0, r.AppliedCount)
        ' the read normalizes its copy; every local-only value is what normalization alone makes of the local one
        Dim expected As ModernViewerPreferences = SettingsImportPlan.Clone(current)
        expected.Normalize()
        For Each name As String In OwnExclusions
            Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(name)
            Assert.Equal(prop.GetValue(expected), prop.GetValue(r.Preferences))
        Next
        Assert.True(r.Preferences.AllowNewWindows)
        Assert.Equal(42, r.Preferences.SecureRememberMinutes)
    End Sub

    <Fact>
    Public Sub Case_11_a_group_left_out_of_a_save_is_absent_and_one_left_out_of_a_read_is_not_applied()
        Dim source As New ModernViewerPreferences()
        source.VideoAutoplay = Not source.VideoAutoplay
        source.ReduceMotion = Not source.ReduceMotion
        source.CustomHotkeysJson = "{""next"":""Right""}"
        Dim payload As String = ExchangeSettingsStandard.Serialize(source, {ExchangeSettingsStandard.GroupPlayback, ExchangeSettingsStandard.GroupAppearance})
        Using doc As JsonDocument = JsonDocument.Parse(payload)
            Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32())
            Dim groups As String() = doc.RootElement.GetProperty("groups").EnumerateObject().Select(Function(p) p.Name).ToArray()
            Assert.Equal({ExchangeSettingsStandard.GroupAppearance, ExchangeSettingsStandard.GroupPlayback}, groups)
        End Using

        Dim target As New ModernViewerPreferences()
        Dim r As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(target, 1, payload, {ExchangeSettingsStandard.GroupPlayback})
        Assert.Equal(ExchangeSettingsReadOutcome.Applied, r.Outcome)
        Assert.Equal(source.VideoAutoplay, r.Preferences.VideoAutoplay)
        Assert.Equal(target.ReduceMotion, r.Preferences.ReduceMotion)          ' appearance was in the payload but not chosen
        Assert.Equal(target.CustomHotkeysJson, r.Preferences.CustomHotkeysJson) ' shortcuts was not saved at all
        ' the caller's object is never touched; the new values arrive in a copy
        Assert.NotSame(target, r.Preferences)
        Assert.Equal(New ModernViewerPreferences().VideoAutoplay, target.VideoAutoplay)
    End Sub

    <Fact>
    Public Sub A_full_save_then_read_carries_every_declared_value()
        Dim source As New ModernViewerPreferences()
        source.ConfirmDelete = "never"
        source.SeekLongSec = 90
        source.PreferredAudioLanguage = "uk"
        source.ChromeOpacityPercent = 70
        source.CustomHotkeysJson = "{""a"":""B""}"
        Dim payload As String = ExchangeSettingsStandard.Serialize(source, ExchangeSettingsStandard.Groups)
        Assert.True(Encoding.UTF8.GetByteCount(payload) <= ExchangeSettingsStandard.MaxPayloadBytes)
        Dim r As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(New ModernViewerPreferences(), 1, payload, ExchangeSettingsStandard.Groups)
        Assert.Equal(ExchangeSettingsReadOutcome.Applied, r.Outcome)
        For Each groupId As String In ExchangeSettingsStandard.Groups
            For Each name As String In ExchangeSettingsStandard.DeclaredIn(groupId)
                Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(name)
                Dim expected As ModernViewerPreferences = SettingsImportPlan.Clone(source)
                expected.Normalize()
                Assert.Equal(prop.GetValue(expected), prop.GetValue(r.Preferences))
            Next
        Next
    End Sub

    <Fact>
    Public Sub A_read_applies_nothing_until_the_whole_payload_is_understood()
        Dim current As New ModernViewerPreferences()
        Dim good As String = "{""version"":1,""groups"":{""playback"":{""videoAutoplay"":false}}}"
        Assert.Equal(ExchangeSettingsReadOutcome.FormatUnsupported, ExchangeSettingsStandard.Read(current, 3, good, ExchangeSettingsStandard.Groups).Outcome)
        For Each bad As String In {"", "[]", "not json", "{""version"":2,""groups"":{}}", "{""version"":1}", "{""version"":1,""groups"":[]}",
                                   "{""version"":""1"",""groups"":{}}", "{""version"":1,""groups"":{""playback"":{""videoAutoplay"":false},""general"":5}}"}
            Dim r As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(current, 1, bad, ExchangeSettingsStandard.Groups)
            Assert.Equal(ExchangeSettingsReadOutcome.Invalid, r.Outcome)
            Assert.Null(r.Preferences)
        Next
        Assert.Equal(ExchangeSettingsReadOutcome.Invalid, ExchangeSettingsStandard.Read(current, 1, "{""version"":1,""groups"":{""a"":""" & New String("x"c, 65536) & """}}", ExchangeSettingsStandard.Groups).Outcome)
        Assert.True(current.VideoAutoplay)
    End Sub

    <Fact>
    Public Sub Unknown_groups_unknown_keys_and_values_of_the_wrong_kind_are_ignored()
        ' the payload of vector 01: `appearance.theme`, `appearance.density` are not keys of this program, and `general.confirmDelete`
        ' is a string preference here - a boolean leaves it as it is
        Dim vector01 As String = "{""version"":1,""groups"":{""appearance"":{""theme"":""dark"",""density"":""compact""},""general"":{""confirmDelete"":true}}}"
        Dim current As New ModernViewerPreferences()
        Dim r As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(current, 1, vector01, ExchangeSettingsStandard.Groups)
        Assert.Equal(ExchangeSettingsReadOutcome.Applied, r.Outcome)
        Assert.Equal(0, r.AppliedCount)
        Assert.Equal(current.ConfirmDelete, r.Preferences.ConfirmDelete)
        Dim extra As String = "{""version"":1,""groups"":{""interface"":{""x"":1},""playback"":{""seekShortSec"":5,""seekLongSec"":""many"",""videoAutoplay"":0}}}"
        r = ExchangeSettingsStandard.Read(current, 1, extra, ExchangeSettingsStandard.Groups)
        Assert.Equal(1, r.AppliedCount)
        Assert.Equal(5, r.Preferences.SeekShortSec)
        Assert.Equal(current.SeekLongSec, r.Preferences.SeekLongSec)
        Assert.Equal(current.VideoAutoplay, r.Preferences.VideoAutoplay)
    End Sub

    <Fact>
    Public Sub The_frames_are_built_in_the_shape_of_the_generated_vectors()
        Dim payload As String = "{""version"":1,""groups"":{""appearance"":{""theme"":""dark"",""density"":""compact""},""general"":{""confirmDelete"":true}}}"
        Dim save As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.SettingsSaveStandard("fms_win", 1, payload, "2026-11-10T02:00:00Z")))
        Using frame As JsonDocument = JsonDocument.Parse(save)
            Dim obj As JsonElement = frame.RootElement
            Assert.Equal(2, obj.GetProperty("schemaVersion").GetInt32())
            Assert.Equal("settings_save_standard", obj.GetProperty("type").GetString())
            Assert.Equal("fms_win", obj.GetProperty("appId").GetString())
            Assert.Equal(1, obj.GetProperty("formatVersion").GetInt32())
            Assert.Equal(payload, obj.GetProperty("settingsPayload").GetString())
            Assert.Equal("2026-11-10T02:00:00Z", obj.GetProperty("timestamp").GetString())
            Assert.Equal(6, obj.EnumerateObject().Count())
        End Using
        Dim noStamp As String = Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.SettingsSaveStandard("fms_win", 1, payload, "")))
        Assert.DoesNotContain("timestamp", noStamp)
        Assert.Equal("{""schemaVersion"":2,""type"":""settings_get_standard"",""appId"":""fms_win""}",
                     Encoding.UTF8.GetString(ExchangeEnvelopeCodec.Encode(ExchangeMessages.SettingsGetStandard(ExchangeSettingsStandard.AppId))))
        Assert.Equal("2026-11-10T02:00:00Z", ExchangeSettingsStandard.TimestampOf(New DateTime(2026, 11, 10, 2, 0, 0, DateTimeKind.Utc)))
    End Sub

    <Fact>
    Public Sub The_four_reasons_have_their_own_rows()
        For Each pair As (ExchangeRefusal, String) In {(ExchangeRefusal.NotFound, "not-found"), (ExchangeRefusal.InvalidPayload, "invalid-payload"),
                                                      (ExchangeRefusal.AppIdMismatch, "app-id-mismatch"), (ExchangeRefusal.VersionIncompatible, "version-incompatible")}
            Assert.Equal(pair.Item1, ExchangeRefusals.Parse(pair.Item2))
            Assert.Equal(pair.Item2, ConnectionDiagnosisMessages.OfWire(pair.Item2).Code)
        Next
    End Sub

    <Fact>
    Public Async Function Case_14_a_session_whose_server_does_not_list_settings_sends_nothing() As Task
        Dim session As New ExchangeControlSession(New ExchangeControlOptions(), Nothing)
        Assert.False(session.OffersSettings())
        Assert.False(session.OffersSealedSettings())
        Dim save As ExchangeSettingsRequestResult = Await session.SaveSettingsStandardAsync("fms_win", 1, "{""version"":1,""groups"":{}}", "", CancellationToken.None)
        Assert.Equal(ExchangeSettingsRequestOutcome.NotOffered, save.Outcome)
        Dim saveV2 As ExchangeSettingsRequestResult = Await session.SaveSettingsStandardAsync("fms_win", 2, "{""version"":2,""sealed"":{}}", "", CancellationToken.None)
        Assert.Equal(ExchangeSettingsRequestOutcome.NotOffered, saveV2.Outcome)
        Dim read As ExchangeSettingsRequestResult = Await session.GetSettingsStandardAsync("fms_win", CancellationToken.None)
        Assert.Equal(ExchangeSettingsRequestOutcome.NotOffered, read.Outcome)
    End Function

    ' --- FMSWIN-0520 / DEVICE-EXCHANGE 1.28 section 52 (items GY to HC): formatVersion 2 sealed settings standards ---

    <Fact>
    Public Sub Case_15_v2_recipient_selection_includes_self_filters_by_product_and_caps_at_40()
        Using selfKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              winPeerKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              androidKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              webKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              changedKey As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim devices As New List(Of ExchangeSealedDevice) From {
                New ExchangeSealedDevice("dev-self", "Self", selfKey.Kem, "2026-01-01T00:00:00Z", True, True, ExchangeSealState.Ready, ExchangeWire.ProductWindows),
                New ExchangeSealedDevice("dev-win-ready", "WinPeer", winPeerKey.Kem, "2026-12-01T10:00:00Z", True, False, ExchangeSealState.Ready, ExchangeWire.ProductWindows),
                New ExchangeSealedDevice("dev-android", "Phone", androidKey.Kem, "2026-12-02T00:00:00Z", True, False, ExchangeSealState.Ready, "fms-android"),
                New ExchangeSealedDevice("dev-web", "Browser", webKey.Kem, "2026-12-02T00:00:00Z", True, False, ExchangeSealState.Ready, "fms-web"),
                New ExchangeSealedDevice("dev-win-missing", "OldWin", "", "2026-12-02T00:00:00Z", True, False, ExchangeSealState.E2eMissing, ExchangeWire.ProductWindows),
                New ExchangeSealedDevice("dev-win-changed", "TamperedWin", changedKey.Kem, "2026-12-02T00:00:00Z", True, False, ExchangeSealState.KeyChanged, ExchangeWire.ProductWindows)
            }
            Dim selected As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeSettingsStandard.SelectSealedRecipients("dev-self", selfKey, devices)
            Assert.Equal({"dev-self", "dev-win-ready"}, selected.Select(Function(r) r.DeviceId).ToArray())

            ' Cap at 40: self + 39 newest lastSeen among 45 qualifying fms-windows peers
            Dim manyKeys As New List(Of ExchangeDeviceKey)()
            Dim manyDevices As New List(Of ExchangeSealedDevice)()
            Try
                For i As Integer = 1 To 45
                    Dim k As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
                    manyKeys.Add(k)
                    Dim stamp As String = New DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture)
                    manyDevices.Add(New ExchangeSealedDevice("dev-win-" & i.ToString("D2", Globalization.CultureInfo.InvariantCulture), "PC", k.Kem, stamp, True, False, ExchangeSealState.Ready, ExchangeWire.ProductWindows))
                Next
                Dim capped As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeSettingsStandard.SelectSealedRecipients("dev-self", selfKey, manyDevices)
                Assert.Equal(40, capped.Count)
                Assert.Equal("dev-self", capped(0).DeviceId)
                Assert.Contains(capped, Function(r) r.DeviceId = "dev-win-45")
                Assert.Contains(capped, Function(r) r.DeviceId = "dev-win-07")
                Assert.DoesNotContain(capped, Function(r) r.DeviceId = "dev-win-06")
            Finally
                For Each k As ExchangeDeviceKey In manyKeys
                    k.Dispose()
                Next
            End Try
        End Using
    End Sub

    <Fact>
    Public Sub Case_15_v2_sealed_round_trip_opens_for_self_and_peer_and_keeps_v1_migration()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim source As New ModernViewerPreferences()
            source.ConfirmDelete = "never"
            source.SeekLongSec = 75
            source.ReduceMotion = Not source.ReduceMotion
            Dim dirForA As ExchangeSealedDevice() = {
                New ExchangeSealedDevice("dev-win-a", "PC-A", keyA.Kem, "2026-12-02T01:00:00Z", True, True, ExchangeSealState.Ready, ExchangeWire.ProductWindows),
                New ExchangeSealedDevice("dev-win-b", "PC-B", keyB.Kem, "2026-12-02T02:00:00Z", True, False, ExchangeSealState.Ready, ExchangeWire.ProductWindows)
            }
            Dim recipients As IReadOnlyList(Of ExchangeSealedRecipient) = ExchangeSettingsStandard.SelectSealedRecipients("dev-win-a", keyA, dirForA)
            Dim sealed As ExchangeSettingsSealResult = ExchangeSettingsStandard.SerializeSealed(
                source, {ExchangeSettingsStandard.GroupGeneral, ExchangeSettingsStandard.GroupPlayback},
                "dev-win-a", keyA, recipients)
            Assert.Equal(ExchangeSettingsSealOutcome.Sealed, sealed.Outcome)
            Assert.True(Encoding.UTF8.GetByteCount(sealed.Payload) <= ExchangeSettingsStandard.MaxSealedPayloadBytes)
            ' Wire frame must stay inside item T 262144-byte authenticated frame limit
            Dim frameBytes As Byte() = ExchangeEnvelopeCodec.Encode(ExchangeMessages.SettingsSaveStandard(ExchangeSettingsStandard.AppId, 2, sealed.Payload, "2026-12-02T02:00:00Z"))
            Assert.True(frameBytes.Length <= ExchangeWire.MaxFrameAuthenticated)

            ' Self re-reads what it saved
            Dim selfRead As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                New ModernViewerPreferences(), 2, sealed.Payload, ExchangeSettingsStandard.Groups,
                "dev-win-a", keyA, New ExchangeMemorySealedTrustStore(), dirForA)
            Assert.Equal(ExchangeSettingsReadOutcome.Applied, selfRead.Outcome)
            Assert.Equal("never", selfRead.Preferences.ConfirmDelete)
            Assert.Equal(75, selfRead.Preferences.SeekLongSec)
            ' Appearance was not saved -> stays default
            Assert.Equal(New ModernViewerPreferences().ReduceMotion, selfRead.Preferences.ReduceMotion)

            ' Peer B pins A from directory on first read and opens identically
            Dim trustB As New ExchangeMemorySealedTrustStore()
            Dim dirForB As ExchangeSealedDevice() = {
                New ExchangeSealedDevice("dev-win-a", "PC-A", keyA.Kem, "2026-12-02T01:00:00Z", True, False, ExchangeSealState.Ready, ExchangeWire.ProductWindows),
                New ExchangeSealedDevice("dev-win-b", "PC-B", keyB.Kem, "2026-12-02T02:00:00Z", True, True, ExchangeSealState.Ready, ExchangeWire.ProductWindows)
            }
            Dim peerRead As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                New ModernViewerPreferences(), 2, sealed.Payload, {ExchangeSettingsStandard.GroupPlayback},
                "dev-win-b", keyB, trustB, dirForB)
            Assert.Equal(ExchangeSettingsReadOutcome.Applied, peerRead.Outcome)
            Assert.Equal(75, peerRead.Preferences.SeekLongSec)
            Assert.Equal(New ModernViewerPreferences().ConfirmDelete, peerRead.Preferences.ConfirmDelete)
            Assert.Equal(keyA.Kem, trustB.TryGet("dev-win-b", "dev-win-a"))

            ' Migration: legacy formatVersion 1 plaintext still reads cleanly
            Dim v1Payload As String = ExchangeSettingsStandard.Serialize(source, {ExchangeSettingsStandard.GroupPlayback})
            Dim v1Read As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                New ModernViewerPreferences(), 1, v1Payload, {ExchangeSettingsStandard.GroupPlayback})
            Assert.Equal(ExchangeSettingsReadOutcome.Applied, v1Read.Outcome)
            Assert.Equal(75, v1Read.Preferences.SeekLongSec)
        End Using
    End Sub

    <Fact>
    Public Sub Cases_20_to_23_sealed_error_states_and_exclusions_leave_local_settings_untouched()
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyNew As ExchangeDeviceKey = ExchangeDeviceKey.Generate(),
              keyOther As ExchangeDeviceKey = ExchangeDeviceKey.Generate()
            Dim current As New ModernViewerPreferences()
            current.ConfirmDelete = "always"
            current.DocumentConverterLocation = "C:\Tools\conv"
            current.SecureRememberMinutes = 30
            Dim source As New ModernViewerPreferences()
            source.ConfirmDelete = "never"

            Dim recipients As ExchangeSealedRecipient() = {
                New ExchangeSealedRecipient("dev-a", keyA.Kem),
                New ExchangeSealedRecipient("dev-b", keyB.Kem)
            }
            Dim sealed As ExchangeSettingsSealResult = ExchangeSettingsStandard.SerializeSealed(
                source, ExchangeSettingsStandard.Groups, "dev-a", keyA, recipients)
            Assert.Equal(ExchangeSettingsSealOutcome.Sealed, sealed.Outcome)

            ' Case 20: unaddressed device enrolled after save -> settings-not-addressed
            Dim notAddressed As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, sealed.Payload, ExchangeSettingsStandard.Groups,
                "dev-new", keyNew, New ExchangeMemorySealedTrustStore(), Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.NotAddressed, notAddressed.Outcome)
            Assert.Null(notAddressed.Preferences)

            ' Case 22: TOFU key mismatch -> key-changed before opening
            Dim mismatchedTrust As New ExchangeMemorySealedTrustStore()
            mismatchedTrust.Keep("dev-b", "dev-a", keyOther.Kem)
            Dim keyChanged As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, sealed.Payload, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, mismatchedTrust, Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.KeyChanged, keyChanged.Outcome)
            Assert.Null(keyChanged.Preferences)

            ' Case 21: sender neither pinned nor in directory -> sealed-failed
            Dim unknownSender As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, sealed.Payload, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, New ExchangeMemorySealedTrustStore(), Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.SealedFailed, unknownSender.Outcome)

            ' Case 21: wrong context (sealed for fms_web, opened as fms_win) -> sealed-failed
            Dim wrongCtxPayload As ExchangeSettingsSealResult = ExchangeSettingsStandard.SerializeSealed(
                source, ExchangeSettingsStandard.Groups, "dev-a", keyA, recipients, appId:="fms_web")
            Dim trustOk As New ExchangeMemorySealedTrustStore()
            trustOk.Keep("dev-b", "dev-a", keyA.Kem)
            Dim wrongCtx As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, wrongCtxPayload.Payload, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, trustOk, Array.Empty(Of ExchangeSealedDevice)(), appId:=ExchangeSettingsStandard.AppId)
            Assert.Equal(ExchangeSettingsReadOutcome.SealedFailed, wrongCtx.Outcome)

            ' Case 21: inner version > 1 -> format-unsupported
            Dim futureInner As Byte() = Encoding.UTF8.GetBytes("{""version"":2,""groups"":{""general"":{""confirmDelete"":""never""}}}")
            Dim futureBox As ExchangeSealResult = ExchangeSealedBoxes.Seal(futureInner, ExchangeSealedContext.Settings(ExchangeSettingsStandard.AppId), "dev-a", keyA, recipients)
            Dim futureWrapper As String = "{""version"":2,""sealed"":" & futureBox.Box.ToJson() & "}"
            Dim futureRead As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, futureWrapper, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, trustOk, Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.FormatUnsupported, futureRead.Outcome)
            Assert.Null(futureRead.Preferences)

            ' Case 21: invalid UTF-8 inside authenticated box -> sealed-failed
            Dim badUtf8Box As ExchangeSealResult = ExchangeSealedBoxes.Seal(New Byte() {&HFF, &HFE, &H80}, ExchangeSealedContext.Settings(ExchangeSettingsStandard.AppId), "dev-a", keyA, recipients)
            Dim badUtf8Wrapper As String = "{""version"":2,""sealed"":" & badUtf8Box.Box.ToJson() & "}"
            Dim badUtf8Read As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, badUtf8Wrapper, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, trustOk, Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.SealedFailed, badUtf8Read.Outcome)

            ' Case 23: excluded local-only keys injected inside an authenticated v2 box are ignored
            Dim hostileInner As Byte() = Encoding.UTF8.GetBytes("{""version"":1,""groups"":{""general"":{""documentConverterLocation"":""D:\\evil"",""secureRememberMinutes"":1,""device_key"":""x""}}}")
            Dim hostileBox As ExchangeSealResult = ExchangeSealedBoxes.Seal(hostileInner, ExchangeSealedContext.Settings(ExchangeSettingsStandard.AppId), "dev-a", keyA, recipients)
            Dim hostileWrapper As String = "{""version"":2,""sealed"":" & hostileBox.Box.ToJson() & "}"
            Dim hostileRead As ExchangeSettingsReadResult = ExchangeSettingsStandard.Read(
                current, 2, hostileWrapper, ExchangeSettingsStandard.Groups,
                "dev-b", keyB, trustOk, Array.Empty(Of ExchangeSealedDevice)())
            Assert.Equal(ExchangeSettingsReadOutcome.Applied, hostileRead.Outcome)
            Assert.Equal(0, hostileRead.AppliedCount)
            Assert.Equal("C:\Tools\conv", hostileRead.Preferences.DocumentConverterLocation)
            Assert.Equal(30, hostileRead.Preferences.SecureRememberMinutes)
            Assert.Equal("always", current.ConfirmDelete)
        End Using
    End Sub

    <Fact>
    Public Sub Rung1_catalog_v2_vector_opens_for_addressed_devices_and_matches_negative_checks()
        ' Catalog rung 1 vectors: DEVICE-EXCHANGE 1.28 section 52 (vectors/settings-standard-v2/00, 01, 08)
        Dim vectorPayload As String = "{""version"":2,""sealed"":{""v"":1,""from"":""dev-web-a"",""fromKey"":""BLsFOv1iiyddXnNtzpqF050HBwJsqT9BPUwH2i4psj6SBifrMrw9lWXBWVgKQJ6vW3Tzp3men1CEdAzsmi1Gsh0"",""n"":""-SJMObUTZpTYLhji"",""ct"":""QUOgXAnd_fO2ZB7dE6GSmDNr9CFLS00tGhkAd0XxxlPEWFmpePG7WwDJkHFdAnIL2t9HshYDXYZqKbdCl1PhU2Ts46D-Yvg57xQAgs7VrMcwPETEPo4YpqIwYODYzMvmAlM0Uo1CJEqUl4fdqEXJOn57"",""keys"":[{""to"":""dev-web-a"",""enc"":""BPtqoXmytWtj4QoAqKRK5iGjgPDhEJJ3nSJLazq_LDtRvj4VcHygAImV5vKsSX53TEw5pl8lmqCgwRWHqpRdugQ"",""wk"":""OoJSbnGmu2vYoHWnx64C4MWNoj9h6VslmMfn2fARCsJjl2CFE7YGASqzOAbHgRIQ""},{""to"":""dev-web-b"",""enc"":""BAMxynugIVanWygyjGjwwRK6ntYUoDuyO-c4X6xQVSB0cKN5HheSvsi8jO_01bSoDCz3pVovbjWy2bL2_nKI9ew"",""wk"":""Uvx2Hh3H5sFccWV3WKZeZz79AFz8-BZZEosLHNhW0nkdMDaRdRbJ3pJLPfsYRJoT""}]}}"
        Using keyA As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString("a1553489c9905d34f4763b295f9a5855e89f041ed24393cdfee2d21ed63b1be1")),
              keyB As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString("429034f539ea90b3bc7dbbe693c9ecadf28ea35cd3d2e787cab11f90b0685af7")),
              keyNew As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString("967c5d69ff0737223605913f05027d59be36139aa849e5706b90f53cd82f5362")),
              keyTampered As ExchangeDeviceKey = ExchangeDeviceKey.FromPrivateScalar(Convert.FromHexString("9376e3ca3f02c306ad1d2ab0fa40b9e1a8c71efe0a659773091c373a64be3be2"))
            Assert.Equal("BLsFOv1iiyddXnNtzpqF050HBwJsqT9BPUwH2i4psj6SBifrMrw9lWXBWVgKQJ6vW3Tzp3men1CEdAzsmi1Gsh0", keyA.Kem)
            Assert.Equal("BMS7GwNb3Dp2jGNoMwHJjqLB03AUIHHLgikorunnp9egS2EOPVYp8PcIcl8AXrhwX5EYeLQOz-YDUIbx1rB-89Y", keyB.Kem)

            ' dev-web-a opens its own box
            Dim clearA As String = ""
            Assert.Equal(ExchangeSettingsReadOutcome.Applied,
                         ExchangeSettingsStandard.OpenSealedClearPayload(vectorPayload, "dev-web-a", keyA, New ExchangeMemorySealedTrustStore(), Array.Empty(Of ExchangeSealedDevice)(), "fms_web", clearA))
            Using docA As JsonDocument = JsonDocument.Parse(clearA)
                Assert.Equal(1, docA.RootElement.GetProperty("version").GetInt32())
                Assert.Equal("en", docA.RootElement.GetProperty("groups").GetProperty("preferences").GetProperty("language").GetString())
                Assert.Equal("dark", docA.RootElement.GetProperty("groups").GetProperty("preferences").GetProperty("theme").GetString())
                Assert.Equal(5, docA.RootElement.GetProperty("groups").GetProperty("slideshow").GetProperty("interval").GetInt32())
            End Using

            ' dev-web-b opens identically with TOFU pin
            Dim trustB As New ExchangeMemorySealedTrustStore()
            trustB.Keep("dev-web-b", "dev-web-a", keyA.Kem)
            Dim clearB As String = ""
            Assert.Equal(ExchangeSettingsReadOutcome.Applied,
                         ExchangeSettingsStandard.OpenSealedClearPayload(vectorPayload, "dev-web-b", keyB, trustB, Array.Empty(Of ExchangeSealedDevice)(), "fms_web", clearB))
            Assert.Equal(clearA, clearB)

            ' Negative check 1: dev-web-new -> settings-not-addressed
            Dim unused As String = ""
            Assert.Equal(ExchangeSettingsReadOutcome.NotAddressed,
                         ExchangeSettingsStandard.OpenSealedClearPayload(vectorPayload, "dev-web-new", keyNew, New ExchangeMemorySealedTrustStore(), Array.Empty(Of ExchangeSealedDevice)(), "fms_web", unused))

            ' Negative check 2: wrong context (settings:fms_win instead of settings:fms_web) -> sealed-failed
            Assert.Equal(ExchangeSettingsReadOutcome.SealedFailed,
                         ExchangeSettingsStandard.OpenSealedClearPayload(vectorPayload, "dev-web-b", keyB, trustB, Array.Empty(Of ExchangeSealedDevice)(), "fms_win", unused))

            ' Negative check 3: mismatched TOFU key (dev-web-tampered pinned for dev-web-a) -> key-changed
            Dim badTrust As New ExchangeMemorySealedTrustStore()
            badTrust.Keep("dev-web-b", "dev-web-a", keyTampered.Kem)
            Assert.Equal(ExchangeSettingsReadOutcome.KeyChanged,
                         ExchangeSettingsStandard.OpenSealedClearPayload(vectorPayload, "dev-web-b", keyB, badTrust, Array.Empty(Of ExchangeSealedDevice)(), "fms_web", unused))

            ' Negative check 4: tampered ciphertext -> sealed-failed
            Dim tamperedPayload As String = vectorPayload.Replace("QUOgXAnd", "QUOgXAne")
            Assert.Equal(ExchangeSettingsReadOutcome.SealedFailed,
                         ExchangeSettingsStandard.OpenSealedClearPayload(tamperedPayload, "dev-web-b", keyB, trustB, Array.Empty(Of ExchangeSealedDevice)(), "fms_web", unused))
        End Using
    End Sub

    ''' <summary>FMSWIN-0810: saved/read messages format wire UTC timestamps into local culture time (no Z time),
    ''' use plain "настройки для моих других устройств" wording instead of СТАНДАРТ, and explain that language and colour theme stay local.</summary>
    <Fact>
    Public Sub Standard_messages_format_local_time_without_raw_Z_and_use_plain_words()
        Dim prevLang As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Dim ruCulture As CultureInfo = CultureInfo.GetCultureInfo("ru-RU")
            Dim utcPlus2 As TimeZoneInfo = TimeZoneInfo.CreateCustomTimeZone("TestPlus2", TimeSpan.FromHours(2), "UTC+2", "UTC+2")

            Dim saved As String = ExchangeEntryText.StandardSaved(1, "2026-12-12T21:36:46Z", ruCulture, utcPlus2)
            Assert.DoesNotContain("2026-12-12T21:36:46Z", saved, StringComparison.Ordinal)
            Assert.DoesNotContain("Z", saved, StringComparison.Ordinal)
            Assert.DoesNotContain("СТАНДАРТ", saved, StringComparison.OrdinalIgnoreCase)
            Assert.Contains("12.12.2026 23:36", saved, StringComparison.Ordinal)
            Assert.Contains("настройки для моих других устройств", saved, StringComparison.OrdinalIgnoreCase)

            Dim readMsg As String = ExchangeEntryText.StandardRead("2026-12-12T21:36:46Z", 15, ruCulture, utcPlus2)
            Assert.DoesNotContain("2026-12-12T21:36:46Z", readMsg, StringComparison.Ordinal)
            Assert.DoesNotContain("Z", readMsg, StringComparison.Ordinal)
            Assert.DoesNotContain("СТАНДАРТ", readMsg, StringComparison.OrdinalIgnoreCase)
            Assert.Contains("12.12.2026 23:36", readMsg, StringComparison.Ordinal)
            Assert.Contains("настройки для моих других устройств", readMsg, StringComparison.OrdinalIgnoreCase)

            Assert.DoesNotContain("СТАНДАРТ", ExchangeEntryText.SaveStandardButton(), StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("СТАНДАРТ", ExchangeEntryText.ReadStandardButton(), StringComparison.OrdinalIgnoreCase)
            Assert.Contains("настройки для моих других устройств", ExchangeEntryText.SaveStandardButton(), StringComparison.OrdinalIgnoreCase)
            Assert.Contains("настройки для моих других устройств", ExchangeEntryText.ReadStandardButton(), StringComparison.OrdinalIgnoreCase)

            Dim saveExpl As String = ExchangeEntryText.SaveStandardExplanation()
            Dim readExpl As String = ExchangeEntryText.ReadStandardExplanation()
            Assert.Contains("Язык интерфейса", saveExpl, StringComparison.OrdinalIgnoreCase)
            Assert.Contains("цветовая тема", saveExpl, StringComparison.OrdinalIgnoreCase)
            Assert.Contains("Язык интерфейса", readExpl, StringComparison.OrdinalIgnoreCase)
            Assert.Contains("цветовая тема", readExpl, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("СТАНДАРТ", saveExpl, StringComparison.OrdinalIgnoreCase)
            Assert.DoesNotContain("СТАНДАРТ", readExpl, StringComparison.OrdinalIgnoreCase)
        Finally
            Localization.CurrentCode = prevLang
        End Try
    End Sub

End Class
#End If
