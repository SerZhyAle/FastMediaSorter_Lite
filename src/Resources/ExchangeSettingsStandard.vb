#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

' Ticket L0296 (DEVICE-EXCHANGE 1.12 items EN-ER) and ticket FMSWIN-0520 (DEVICE-EXCHANGE 1.28 section 52 items GY-HC):
' the viewer's half of the application settings standard. This program's `appId` is `fms_win` (its devices enroll as
' `fms-windows`). The settings it exchanges are the ones declared below and nothing else: a preference that is not in the
' table is local-only (item EQ), so a new preference stays on this PC until somebody declares it here on purpose.
'
' Format versions:
'   - formatVersion 1: plaintext `{"version":1,"groups":{..}}` (<= 65536 UTF-8 bytes) for servers listing `settings` without
'     `settings-sealed`, and read-compatible for migration (item GY).
'   - formatVersion 2: end-to-end sealed `{"version":2,"sealed":{<item DH box>}}` (<= 122880 UTF-8 bytes outer, <= 65536
'     UTF-8 bytes clear inner JSON) under context `settings:fms_win` for self + trusted `e2e-v1` `fms-windows` devices
'     (up to 40 total) when the server lists `settings`, `settings-sealed` and `sealed` (items GY, GZ, HA, HB).
'
' What is never declared, by the categories of item EQ: secrets (the Secure* group, device keys and tokens live outside this
' model anyway), machine bindings (DocumentConverterLocation and every other path or folder), window and display state (the
' chrome rows' places and pins, the recipients overlay's position and width, the interface scale), and what is not a setting
' (the *History members, cache sizes, recent-list limits, the "asked once" markers). AllowNewWindows is written straight to the
' registry by its own check box (053 F-18) and stays local as well.
'
' Both ends hold the exclusions: the serializer writes only declared keys, and the reader applies only declared keys - a
' foreign, old or hostile payload cannot reach a local-only value. A read is a point in time (item ER): nothing here keeps a
' link to the server, and nothing is sent when a local value changes afterwards.
'
' Mainline only, like the rest of the exchange client; the net48 viewer project lists no exchange file (DualModeGateGuardTests).

''' <summary>The result of reading a standard into the local preferences.</summary>
Friend Enum ExchangeSettingsReadOutcome
    ''' <summary>The payload was understood and the chosen groups were applied to <see cref="ExchangeSettingsReadResult.Preferences"/>.</summary>
    Applied = 0
    ''' <summary>The standard's `formatVersion` or inner `version` is newer than this program implements: nothing applied (`format-unsupported`).</summary>
    FormatUnsupported = 1
    ''' <summary>The plaintext payload is not one object of the shape of item EO: nothing applied.</summary>
    Invalid = 2
    ''' <summary>Item HB: sealed `formatVersion` 2 box has no `keys` entry for this device (`settings-not-addressed`).</summary>
    NotAddressed = 3
    ''' <summary>Item HB: sealed `formatVersion` 2 box `fromKey` differs from the kept TOFU key (`key-changed`).</summary>
    KeyChanged = 4
    ''' <summary>Item HB: sealed `formatVersion` 2 wrapper/box/sender/AEAD/UTF-8/JSON validation failed (`sealed-failed`).</summary>
    SealedFailed = 5
    ''' <summary>Item DP: sealed `formatVersion` 2 standard cannot be opened because this device holds no own E2E key (`e2e-missing`).</summary>
    E2eMissing = 6
End Enum

''' <summary>The outcome of sealing a `formatVersion` 2 settings standard payload (item GZ).</summary>
Friend Enum ExchangeSettingsSealOutcome
    Sealed = 0
    E2eMissing = 1
    TooLarge = 2
    Failed = 3
End Enum

Friend NotInheritable Class ExchangeSettingsSealResult

    Public ReadOnly Outcome As ExchangeSettingsSealOutcome
    ''' <summary>The compact `{"version":2,"sealed":{..}}` JSON string when <see cref="Outcome"/> is Sealed; "" otherwise.</summary>
    Public ReadOnly Payload As String

    Public Sub New(outcome As ExchangeSettingsSealOutcome, payload As String)
        Me.Outcome = outcome
        Me.Payload = If(payload, "")
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeSettingsSealResult " & Outcome.ToString()
    End Function

End Class

Friend NotInheritable Class ExchangeSettingsReadResult

    Public ReadOnly Outcome As ExchangeSettingsReadOutcome
    ''' <summary>A NEW preferences object (the caller's is never touched) holding the applied values, normalized; Nothing unless Applied.</summary>
    Public ReadOnly Preferences As ModernViewerPreferences
    ''' <summary>How many declared values the payload carried for the chosen groups and were taken.</summary>
    Public ReadOnly AppliedCount As Integer

    Public Sub New(outcome As ExchangeSettingsReadOutcome, preferences As ModernViewerPreferences, appliedCount As Integer)
        Me.Outcome = outcome
        Me.Preferences = preferences
        Me.AppliedCount = appliedCount
    End Sub

End Class

Friend NotInheritable Class ExchangeSettingsStandard

    Private Sub New()
    End Sub

    ''' <summary>Item EN: the `appId` of this program, the one its `product` (`fms-windows`) maps to.</summary>
    Public Const AppId As String = "fms_win"
    ''' <summary>Item EN / GY: the device `product` value mapped to <see cref="AppId"/>.</summary>
    Public Const Product As String = ExchangeWire.ProductWindows
    ''' <summary>Item EO: plaintext `formatVersion` 1 (kept for pre-1.28 servers and read migration).</summary>
    Public Const FormatVersion As Integer = 1
    ''' <summary>Item GZ: end-to-end sealed `formatVersion` 2 (context `settings:fms_win`).</summary>
    Public Const FormatVersionSealed As Integer = 2
    ''' <summary>Item EO / GZ: the bound of clear settings JSON, bytes of UTF-8.</summary>
    Public Const MaxPayloadBytes As Integer = 65536
    ''' <summary>Item GZ: the bound of outer `formatVersion` 2 `settingsPayload`, bytes of UTF-8 (120 KiB).</summary>
    Public Const MaxSealedPayloadBytes As Integer = 122880

    ' The group ids are wire values (item EQ: lowercase, never translated); the person sees GroupTitle.
    Public Const GroupGeneral As String = "general"
    Public Const GroupAppearance As String = "appearance"
    Public Const GroupPlayback As String = "playback"
    Public Const GroupShortcuts As String = "shortcuts"

    ''' <summary>The groups of this program, in the order they are shown and written.</summary>
    Public Shared ReadOnly Groups As String() = {GroupGeneral, GroupAppearance, GroupPlayback, GroupShortcuts}

    ' group -> the declared exchangeable preferences of ModernViewerPreferences, in the order they are written
    Private Shared ReadOnly Declared As New Dictionary(Of String, String())(StringComparer.Ordinal) From {
        {GroupGeneral, {"NameCollisionPolicy", "AfterFileOperation", "AdvanceAfterCopy", "RevealStatusOnFileOperation",
                        "DeleteToRecycleBin", "ConfirmDelete", "CreateMissingDestination", "IncludeSubfolders", "IncludedExtensions",
                        "SortOtherFiles", "DocumentExtensions", "OtherExtensions", "IncludeVideoInNavigation",
                        "IncludeAudioInNavigation", "IncludeDocumentInNavigation", "StartupOpenMode"}},
        {GroupAppearance, {"NewImageScaleMode", "ReduceMotion", "ModernChrome", "ChromeOpacityPercent", "ChromeCornerRadius",
                           "ChromeSize", "ChromeScalePercent", "RecipientsOverlayFontSize", "RecipientsOverlayOpacity", "RecipientsOverlayVisibleRows",
                           "PanelViewMode", "FileManagerViewMode", "FileManagerShowHiddenFiles", "FilesPaneModeA", "FilesPaneModeB"}},
        {GroupPlayback, {"SlideshowRandomOrder", "StopSlideshowOnManualNavigation", "SlideshowUiMode", "VideoAutoplay",
                         "RememberVideoPosition", "VideoControlsHideDelaySec", "ShowVideoControlsWhenPaused", "VideoSingleClickAction",
                         "VideoEndAction", "PreferredAudioLanguage", "PreferredSubtitleLanguage", "SeekShortSec", "SeekMediumSec",
                         "SeekLongSec", "HideCursorAfterSec", "AudioEndAction", "AudioControlsAlwaysVisible", "AudioVisualiser",
                         "AnimatedViaVideo", "ResumeLastPlayback"}},
        {GroupShortcuts, {"CustomHotkeysJson"}}}

    ''' <summary>The declared preferences of one group (empty for an unknown id).</summary>
    Public Shared Function DeclaredIn(groupId As String) As IReadOnlyList(Of String)
        Dim names As String() = Nothing
        If groupId IsNot Nothing AndAlso Declared.TryGetValue(groupId, names) Then Return names
        Return Array.Empty(Of String)()
    End Function

    ''' <summary>True for a preference this program exchanges; everything else is local-only (item EQ).</summary>
    Public Shared Function IsExchangeable(propertyName As String) As Boolean
        If String.IsNullOrEmpty(propertyName) Then Return False
        For Each names As String() In Declared.Values
            If Array.IndexOf(names, propertyName) >= 0 Then Return True
        Next
        Return False
    End Function

    ''' <summary>The payload key of a preference: its name with a lowercase first letter (`ConfirmDelete` -> `confirmDelete`).</summary>
    Public Shared Function KeyOf(propertyName As String) As String
        If String.IsNullOrEmpty(propertyName) Then Return ""
        Return Char.ToLowerInvariant(propertyName(0)) & propertyName.Substring(1)
    End Function

    Private Shared Function PropertyOf(propertyName As String) As Reflection.PropertyInfo
        Return ModernViewerPreferences.WritableProperties().FirstOrDefault(Function(p) String.Equals(p.Name, propertyName, StringComparison.Ordinal))
    End Function

    ''' <summary>Only the known group ids of <paramref name="chosen"/>, in this program's order, each once.</summary>
    Public Shared Function ChosenGroups(chosen As IEnumerable(Of String)) As IReadOnlyList(Of String)
        If chosen Is Nothing Then Return Array.Empty(Of String)()
        Dim wanted As New HashSet(Of String)(chosen.Where(Function(g) g IsNot Nothing), StringComparer.Ordinal)
        Return Groups.Where(Function(g) wanted.Contains(g)).ToArray()
    End Function

    ''' <summary>Item EO / EQ: `{"version":1,"groups":{..}}` holding the declared values of the chosen groups and nothing else. A
    ''' group left out is absent from the payload (a save replaces the whole standard, so it leaves the server's copy too).</summary>
    Public Shared Function Serialize(preferences As ModernViewerPreferences, chosen As IEnumerable(Of String)) As String
        If preferences Is Nothing Then Throw New ArgumentNullException(NameOf(preferences))
        Using buffer As New MemoryStream()
            Using w As New Utf8JsonWriter(buffer)
                w.WriteStartObject()
                w.WriteNumber("version", FormatVersion)
                w.WriteStartObject("groups")
                For Each groupId As String In ChosenGroups(chosen)
                    w.WriteStartObject(groupId)
                    For Each name As String In Declared(groupId)
                        Dim prop As Reflection.PropertyInfo = PropertyOf(name)
                        If prop Is Nothing Then Continue For
                        WriteValue(w, KeyOf(name), prop.GetValue(preferences))
                    Next
                    w.WriteEndObject()
                Next
                w.WriteEndObject()
                w.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(buffer.ToArray())
        End Using
    End Function

    Private Shared Sub WriteValue(w As Utf8JsonWriter, key As String, value As Object)
        If TypeOf value Is Boolean Then
            w.WriteBoolean(key, CBool(value))
        ElseIf TypeOf value Is Integer Then
            w.WriteNumber(key, CInt(value))
        ElseIf TypeOf value Is Long Then
            w.WriteNumber(key, CLng(value))
        ElseIf TypeOf value Is Double Then
            w.WriteNumber(key, CDbl(value))
        ElseIf TypeOf value Is String Then
            w.WriteString(key, CStr(value))
        End If
        ' any other type is not a value of the standard: left out
    End Sub

    ''' <summary>Item GZ: selects the sealing recipients for `formatVersion` 2 - always includes this device itself (`ownDeviceId` +
    ''' `ownKey.Kem`), plus up to 39 other Ready (`e2e-v1`, trusted TOFU key, not revoked/key-changed/e2e-missing) devices in the
    ''' entry's directory matching <paramref name="product"/>, ordered by `lastSeen` newest first then `deviceId`.</summary>
    Public Shared Function SelectSealedRecipients(ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                                  devices As IReadOnlyList(Of ExchangeSealedDevice),
                                                  Optional product As String = ExchangeWire.ProductWindows) As IReadOnlyList(Of ExchangeSealedRecipient)
        Dim result As New List(Of ExchangeSealedRecipient)()
        If String.IsNullOrEmpty(ownDeviceId) OrElse ownKey Is Nothing OrElse String.IsNullOrEmpty(ownKey.Kem) Then Return result
        result.Add(New ExchangeSealedRecipient(ownDeviceId, ownKey.Kem))
        If devices Is Nothing OrElse String.IsNullOrEmpty(product) Then Return result
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal) From {ownDeviceId}
        Dim qualifying As New List(Of ExchangeSealedDevice)()
        For Each d As ExchangeSealedDevice In devices
            If d Is Nothing OrElse d.IsSelf OrElse d.State <> ExchangeSealState.Ready Then Continue For
            If String.IsNullOrEmpty(d.DeviceId) OrElse String.IsNullOrEmpty(d.Kem) Then Continue For
            If Not String.Equals(d.Product, product, StringComparison.Ordinal) Then Continue For
            If Not seen.Add(d.DeviceId) Then Continue For
            qualifying.Add(d)
        Next
        For Each d As ExchangeSealedDevice In qualifying.
            OrderByDescending(Function(x) x.LastSeen, StringComparer.Ordinal).
            ThenBy(Function(x) x.DeviceId, StringComparer.Ordinal).
            Take(ExchangeSealedBox.MaxRecipients - 1)
            result.Add(New ExchangeSealedRecipient(d.DeviceId, d.Kem))
        Next
        Return result
    End Function

    ''' <summary>Item GZ / EQ: serializes the chosen declared preferences (`<= 65536` UTF-8 bytes clear), seals them into an item DH
    ''' box under context `settings:&lt;appId&gt;`, and wraps the compact JSON as `{"version":2,"sealed":{..}}` (`<= 122880` UTF-8 bytes).</summary>
    Public Shared Function SerializeSealed(preferences As ModernViewerPreferences, chosen As IEnumerable(Of String),
                                           ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                           recipients As IReadOnlyList(Of ExchangeSealedRecipient),
                                           Optional appId As String = ExchangeSettingsStandard.AppId) As ExchangeSettingsSealResult
        If preferences Is Nothing Then Throw New ArgumentNullException(NameOf(preferences))
        If String.IsNullOrEmpty(ownDeviceId) OrElse ownKey Is Nothing Then
            Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.E2eMissing, "")
        End If
        If String.IsNullOrEmpty(appId) OrElse recipients Is Nothing OrElse recipients.Count = 0 OrElse recipients.Count > ExchangeSealedBox.MaxRecipients Then
            Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.Failed, "")
        End If
        Dim hasSelf As Boolean = recipients.Any(Function(r) r IsNot Nothing AndAlso String.Equals(r.DeviceId, ownDeviceId, StringComparison.Ordinal))
        If Not hasSelf Then Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.Failed, "")

        Dim clearJson As String = Serialize(preferences, chosen)
        Dim clearBytes As Byte() = Encoding.UTF8.GetBytes(clearJson)
        If clearBytes.Length > MaxPayloadBytes Then
            Array.Clear(clearBytes, 0, clearBytes.Length)
            Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.TooLarge, "")
        End If
        Try
            Dim sealedResult As ExchangeSealResult = ExchangeSealedBoxes.Seal(
                clearBytes, ExchangeSealedContext.Settings(appId), ownDeviceId, ownKey, recipients)
            Try
                If Not sealedResult.Succeeded OrElse sealedResult.Box Is Nothing Then
                    Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.Failed, "")
                End If
                Dim outer As String = "{""version"":2,""sealed"":" & ExchangeJson.Compact(sealedResult.Box.ToJson()) & "}"
                If Encoding.UTF8.GetByteCount(outer) > MaxSealedPayloadBytes Then
                    Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.TooLarge, "")
                End If
                Return New ExchangeSettingsSealResult(ExchangeSettingsSealOutcome.Sealed, outer)
            Finally
                sealedResult.Wipe()
            End Try
        Finally
            Array.Clear(clearBytes, 0, clearBytes.Length)
        End Try
    End Function

    ''' <summary>Item GZ / HB: validates and opens a `formatVersion` 2 outer `settingsPayload` wrapper under context `settings:&lt;appId&gt;`,
    ''' enforcing byte bounds, box version, recipient addressing (`NotAddressed`), TOFU key checks (`KeyChanged` / directory pin),
    ''' AEAD authentication and strict UTF-8 decoding. On <see cref="ExchangeSettingsReadOutcome.Applied"/>, <paramref name="clearJson"/>
    ''' holds the decrypted clear JSON string.</summary>
    Friend Shared Function OpenSealedClearPayload(payload As String, ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                                  trust As IExchangeSealedTrustStore,
                                                  directoryDevices As IReadOnlyList(Of ExchangeSealedDevice),
                                                  appId As String, ByRef clearJson As String) As ExchangeSettingsReadOutcome
        clearJson = ""
        If String.IsNullOrEmpty(payload) OrElse String.IsNullOrEmpty(appId) OrElse Encoding.UTF8.GetByteCount(payload) > MaxSealedPayloadBytes Then
            Return ExchangeSettingsReadOutcome.SealedFailed
        End If
        Dim box As ExchangeSealedBox = Nothing
        Try
            Using doc As JsonDocument = JsonDocument.Parse(payload)
                Dim root As JsonElement = doc.RootElement
                Dim verEl As JsonElement
                Dim sealedEl As JsonElement
                Dim v As Long
                If root.ValueKind <> JsonValueKind.Object OrElse
                   Not root.TryGetProperty("version", verEl) OrElse verEl.ValueKind <> JsonValueKind.Number OrElse
                   Not verEl.TryGetInt64(v) OrElse v <> FormatVersionSealed OrElse
                   Not root.TryGetProperty("sealed", sealedEl) OrElse sealedEl.ValueKind <> JsonValueKind.Object Then
                    Return ExchangeSettingsReadOutcome.SealedFailed
                End If
                If Not ExchangeSealedBox.TryRead(sealedEl, box) Then Return ExchangeSettingsReadOutcome.SealedFailed
            End Using
        Catch ex As JsonException
            Return ExchangeSettingsReadOutcome.SealedFailed
        End Try

        If box Is Nothing OrElse box.Version <> ExchangeSealedBox.CurrentVersion OrElse box.Keys Is Nothing OrElse box.Keys.Count = 0 Then
            Return ExchangeSettingsReadOutcome.SealedFailed
        End If
        If String.IsNullOrEmpty(ownDeviceId) OrElse ownKey Is Nothing Then
            Return ExchangeSettingsReadOutcome.E2eMissing
        End If

        Dim addressed As Boolean = box.Keys.Any(Function(k) String.Equals(k.ToDeviceId, ownDeviceId, StringComparison.Ordinal))
        If Not addressed Then Return ExchangeSettingsReadOutcome.NotAddressed

        Dim claimedPoint As Byte() = Nothing
        If String.IsNullOrEmpty(box.FromDeviceId) OrElse Not ExchangeDeviceKey.TryParseKem(box.FromKey, claimedPoint) Then
            Return ExchangeSettingsReadOutcome.SealedFailed
        End If

        Dim trustedKem As String = ""
        Dim pinOnOpen As Boolean = False
        If String.Equals(box.FromDeviceId, ownDeviceId, StringComparison.Ordinal) Then
            Dim ownPoint As Byte() = Nothing
            If Not ExchangeDeviceKey.TryParseKem(ownKey.Kem, ownPoint) OrElse
               Not CryptographicOperations.FixedTimeEquals(claimedPoint, ownPoint) Then
                Return ExchangeSettingsReadOutcome.KeyChanged
            End If
            trustedKem = ownKey.Kem
        Else
            Dim kept As String = If(trust Is Nothing, "", trust.TryGet(ownDeviceId, box.FromDeviceId))
            If kept.Length > 0 Then
                Dim keptPoint As Byte() = Nothing
                If Not ExchangeDeviceKey.TryParseKem(kept, keptPoint) OrElse
                   Not CryptographicOperations.FixedTimeEquals(claimedPoint, keptPoint) Then
                    Return ExchangeSettingsReadOutcome.KeyChanged
                End If
                trustedKem = kept
            Else
                Dim sender As ExchangeSealedDevice = If(directoryDevices Is Nothing, Nothing,
                    directoryDevices.FirstOrDefault(Function(d) d IsNot Nothing AndAlso String.Equals(d.DeviceId, box.FromDeviceId, StringComparison.Ordinal)))
                If sender Is Nothing Then Return ExchangeSettingsReadOutcome.SealedFailed
                If sender.State = ExchangeSealState.KeyChanged Then Return ExchangeSettingsReadOutcome.KeyChanged
                If sender.State <> ExchangeSealState.Ready OrElse sender.Kem.Length = 0 Then Return ExchangeSettingsReadOutcome.SealedFailed
                Dim dirPoint As Byte() = Nothing
                If Not ExchangeDeviceKey.TryParseKem(sender.Kem, dirPoint) OrElse
                   Not CryptographicOperations.FixedTimeEquals(claimedPoint, dirPoint) Then
                    Return ExchangeSettingsReadOutcome.SealedFailed
                End If
                trustedKem = sender.Kem
                pinOnOpen = (trust IsNot Nothing)
            End If
        End If

        Dim opened As ExchangeSealedOpenResult = ExchangeSealedBoxes.Open(
            box, ownDeviceId, ownKey, ExchangeSealedContext.Settings(appId), Function(fromId) trustedKem)
        Try
            If opened Is Nothing OrElse Not opened.Succeeded OrElse opened.Payload Is Nothing Then
                Return ExchangeSettingsReadOutcome.SealedFailed
            End If
            If opened.Payload.Length > MaxPayloadBytes Then
                Return ExchangeSettingsReadOutcome.SealedFailed
            End If
            Dim decoded As String
            Try
                Dim strictUtf8 As New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False, throwOnInvalidBytes:=True)
                decoded = strictUtf8.GetString(opened.Payload)
            Catch ex As DecoderFallbackException
                Return ExchangeSettingsReadOutcome.SealedFailed
            End Try
            If pinOnOpen AndAlso Not trust.Keep(ownDeviceId, box.FromDeviceId, box.FromKey) Then
                Dim raced As String = trust.TryGet(ownDeviceId, box.FromDeviceId)
                Return If(raced.Length > 0 AndAlso Not String.Equals(raced, box.FromKey, StringComparison.Ordinal),
                          ExchangeSettingsReadOutcome.KeyChanged, ExchangeSettingsReadOutcome.SealedFailed)
            End If
            clearJson = decoded
            Return ExchangeSettingsReadOutcome.Applied
        Finally
            If opened IsNot Nothing Then opened.Wipe()
        End Try
    End Function

    ''' <summary>Item ER / GY / HB: understands the WHOLE answer before anything is applied, then applies only the chosen groups and only the
    ''' declared keys to a copy of <paramref name="current"/>. Supports both `formatVersion` 1 plaintext (migration compatibility) and
    ''' `formatVersion` 2 sealed standards. A group or a key this program does not know is ignored; a key of the wrong JSON kind is ignored;
    ''' an absent key leaves the local value. <paramref name="current"/> itself is never changed.</summary>
    Public Shared Function Read(current As ModernViewerPreferences, formatVersion As Long, payload As String,
                                chosen As IEnumerable(Of String)) As ExchangeSettingsReadResult
        Return Read(current, formatVersion, payload, chosen, Nothing, Nothing, Nothing, Nothing, AppId)
    End Function

    ''' <summary>Full read overload supporting `formatVersion` 1 plaintext and `formatVersion` 2 sealed standards.</summary>
    Public Shared Function Read(current As ModernViewerPreferences, formatVersion As Long, payload As String,
                                chosen As IEnumerable(Of String), ownDeviceId As String, ownKey As ExchangeDeviceKey,
                                trust As IExchangeSealedTrustStore, directoryDevices As IReadOnlyList(Of ExchangeSealedDevice),
                                Optional appId As String = ExchangeSettingsStandard.AppId) As ExchangeSettingsReadResult
        If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
        If formatVersion > FormatVersionSealed Then
            Return New ExchangeSettingsReadResult(ExchangeSettingsReadOutcome.FormatUnsupported, Nothing, 0)
        End If
        If formatVersion < FormatVersion Then
            Return New ExchangeSettingsReadResult(ExchangeSettingsReadOutcome.Invalid, Nothing, 0)
        End If
        If formatVersion = FormatVersionSealed Then
            Dim clearJson As String = ""
            Dim openOutcome As ExchangeSettingsReadOutcome = OpenSealedClearPayload(
                payload, ownDeviceId, ownKey, trust, directoryDevices, appId, clearJson)
            If openOutcome <> ExchangeSettingsReadOutcome.Applied Then
                Return New ExchangeSettingsReadResult(openOutcome, Nothing, 0)
            End If
            Return ReadClearJson(current, clearJson, chosen, isSealed:=True)
        End If
        Return ReadClearJson(current, payload, chosen, isSealed:=False)
    End Function

    Private Shared Function ReadClearJson(current As ModernViewerPreferences, payload As String,
                                          chosen As IEnumerable(Of String), isSealed As Boolean) As ExchangeSettingsReadResult
        Dim badOutcome As ExchangeSettingsReadOutcome = If(isSealed, ExchangeSettingsReadOutcome.SealedFailed, ExchangeSettingsReadOutcome.Invalid)
        If String.IsNullOrEmpty(payload) OrElse Encoding.UTF8.GetByteCount(payload) > MaxPayloadBytes Then
            Return New ExchangeSettingsReadResult(badOutcome, Nothing, 0)
        End If
        Dim doc As JsonDocument
        Try
            doc = JsonDocument.Parse(payload)
        Catch ex As JsonException
            Return New ExchangeSettingsReadResult(badOutcome, Nothing, 0)
        End Try
        Using doc
            Dim root As JsonElement = doc.RootElement
            Dim version As JsonElement
            Dim groups As JsonElement
            Dim v As Long
            If root.ValueKind <> JsonValueKind.Object OrElse
               Not root.TryGetProperty("version", version) OrElse version.ValueKind <> JsonValueKind.Number OrElse
               Not version.TryGetInt64(v) Then
                Return New ExchangeSettingsReadResult(badOutcome, Nothing, 0)
            End If
            If isSealed AndAlso v > FormatVersion Then
                ' item HB: inner clear `version` exceeds 1 -> `format-unsupported`, nothing applied
                Return New ExchangeSettingsReadResult(ExchangeSettingsReadOutcome.FormatUnsupported, Nothing, 0)
            End If
            If v <> FormatVersion OrElse
               Not root.TryGetProperty("groups", groups) OrElse groups.ValueKind <> JsonValueKind.Object Then
                Return New ExchangeSettingsReadResult(badOutcome, Nothing, 0)
            End If
            For Each g As JsonProperty In groups.EnumerateObject()
                If g.Value.ValueKind <> JsonValueKind.Object Then Return New ExchangeSettingsReadResult(badOutcome, Nothing, 0)
            Next

            Dim result As ModernViewerPreferences = SettingsImportPlan.Clone(current)
            Dim applied As Integer = 0
            For Each groupId As String In ChosenGroups(chosen)
                Dim group As JsonElement
                If Not groups.TryGetProperty(groupId, group) Then Continue For
                For Each name As String In Declared(groupId)
                    Dim value As JsonElement
                    If Not group.TryGetProperty(KeyOf(name), value) Then Continue For
                    Dim prop As Reflection.PropertyInfo = PropertyOf(name)
                    If prop Is Nothing Then Continue For
                    Dim taken As Object = Nothing
                    If Not TryConvert(value, prop.PropertyType, taken) Then Continue For
                    prop.SetValue(result, taken)
                    applied += 1
                Next
            Next
            result.Normalize()
            Return New ExchangeSettingsReadResult(ExchangeSettingsReadOutcome.Applied, result, applied)
        End Using
    End Function

    Private Shared Function TryConvert(value As JsonElement, target As Type, ByRef taken As Object) As Boolean
        If target Is GetType(Boolean) Then
            If value.ValueKind = JsonValueKind.True Then taken = True : Return True
            If value.ValueKind = JsonValueKind.False Then taken = False : Return True
            Return False
        End If
        If target Is GetType(String) Then
            If value.ValueKind <> JsonValueKind.String Then Return False
            taken = value.GetString()
            Return True
        End If
        If value.ValueKind <> JsonValueKind.Number Then Return False
        If target Is GetType(Integer) Then
            Dim i As Integer
            If Not value.TryGetInt32(i) Then Return False
            taken = i
            Return True
        End If
        If target Is GetType(Long) Then
            Dim l As Long
            If Not value.TryGetInt64(l) Then Return False
            taken = l
            Return True
        End If
        If target Is GetType(Double) Then
            Dim d As Double
            If Not value.TryGetDouble(d) OrElse Double.IsNaN(d) OrElse Double.IsInfinity(d) Then Return False
            taken = d
            Return True
        End If
        Return False
    End Function

    ''' <summary>RFC 3339 in UTC, seconds, for the informational `timestamp` of a save.</summary>
    Public Shared Function TimestampOf(utc As DateTime) As String
        Return utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture)
    End Function

End Class

''' <summary>The viewer's live preferences, as the exchange page reaches them: the page is linked into Lite.Tests, which has no
''' viewer window, so the window plugs its two functions in at start-up. Unset, the page shows no settings action.</summary>
Friend NotInheritable Class ExchangeSettingsPort

    Private Sub New()
    End Sub

    ''' <summary>The live preferences object the viewer holds (never a copy).</summary>
    Public Shared Current As Func(Of ModernViewerPreferences)
    ''' <summary>Puts a read standard into the live object and persists it; True when the write reached the registry.</summary>
    Public Shared Apply As Func(Of ModernViewerPreferences, Boolean)
    ''' <summary>After a read: the window hosting the page rebuilds what it shows (may be unset).</summary>
    Public Shared Refresh As Action(Of System.Windows.Forms.Form)

    Public Shared ReadOnly Property IsConnected As Boolean
        Get
            Return Current IsNot Nothing AndAlso Apply IsNot Nothing
        End Get
    End Property

End Class
#End If
