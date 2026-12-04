#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text
Imports System.Text.Json

Friend Enum SharedKeyValueKind
    StringValue = 0
    BooleanValue = 1
    IntegerValue = 2
    StringArrayValue = 3
End Enum

Friend NotInheritable Class SharedKeySpec
    Friend Sub New(key As String, kind As SharedKeyValueKind, supported As Boolean,
                   Optional allowedTokens As String() = Nothing,
                   Optional minInt As Integer = 0, Optional maxInt As Integer = 0,
                   Optional maxLength As Integer = 0)
        Me.Key = key
        Me.Kind = kind
        Me.Supported = supported
        Me.AllowedTokens = allowedTokens
        Me.MinInt = minInt
        Me.MaxInt = maxInt
        Me.MaxLength = maxLength
    End Sub

    Friend ReadOnly Property Key As String
    Friend ReadOnly Property Kind As SharedKeyValueKind
    Friend ReadOnly Property Supported As Boolean
    Friend ReadOnly Property AllowedTokens As String()
    Friend ReadOnly Property MinInt As Integer
    Friend ReadOnly Property MaxInt As Integer
    Friend ReadOnly Property MaxLength As Integer
End Class

''' <summary>
''' Viewer preferences that live outside <see cref="ModernViewerPreferences"/> (registry/service-owned
''' UI language, UI theme mode, and base slideshow interval) so shared-envelope export, preview,
''' and rollback cover them atomically without coupling <see cref="SettingsImport"/> to WinForms or UI hosts.
''' </summary>
Friend NotInheritable Class SettingsHostState
    Public Property UiLanguage As String = "en"
    Public Property UiTheme As String = "system"
    Public Property SlideshowIntervalSec As Integer = 10

    Friend Shared Function FromIntervalMs(ms As Integer) As Integer
        Dim seconds As Integer = CInt(Math.Round(ms / 1000.0R, MidpointRounding.AwayFromZero))
        Return Math.Max(1, Math.Min(120, seconds))
    End Function

    Friend Function Clone() As SettingsHostState
        Return New SettingsHostState With {
            .UiLanguage = UiLanguage,
            .UiTheme = UiTheme,
            .SlideshowIntervalSec = SlideshowIntervalSec
        }
    End Function

    Friend Sub Normalize()
        UiLanguage = Localization.Normalize(UiLanguage)
        UiTheme = ThemeModes.ToSetting(ThemeModes.Parse(UiTheme))
        SlideshowIntervalSec = Math.Max(1, Math.Min(120, SlideshowIntervalSec))
    End Sub
End Class

''' <summary>
''' SETTINGS-BACKUP 0.2 shared UTF-8 JSON interchange envelope ("sza-settings-backup" 1.0) and
''' 41-key shared stable registry codec.
''' </summary>
Friend Module SettingsBackupEnvelope

    Friend Const FormatId As String = "sza-settings-backup"
    Friend Const MajorVersion As Integer = 1
    Friend Const MinorVersion As Integer = 0
    Friend Const ProducerId As String = "fms-lite"
    Friend Const MaxBytes As Integer = 1048576
    Friend Const MaxDepth As Integer = 8

    Friend ReadOnly CanonicalExcludedCategories As String() = {
        "credentials",
        "passwords",
        "pins",
        "tokens",
        "privateKeys",
        "deviceKeys",
        "serverConnections",
        "secretUrls",
        "localPaths",
        "folderHandles",
        "history",
        "trash",
        "installState"
    }

    Private ReadOnly MediaKindTokens As String() = {"image", "video", "audio", "document", "gif", "other"}

    Friend ReadOnly SharedKeys As SharedKeySpec() = {
        New SharedKeySpec("ui.language", SharedKeyValueKind.StringValue, True, maxLength:=16),
        New SharedKeySpec("ui.theme", SharedKeyValueKind.StringValue, True, {"system", "light", "dark"}),
        New SharedKeySpec("ui.reduceMotion", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("ui.keepScreenOnPlayback", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("browse.viewMode", SharedKeyValueKind.StringValue, True, {"grid", "list"}),
        New SharedKeySpec("browse.sortKey", SharedKeyValueKind.StringValue, False, {"name", "date", "size", "type"}),
        New SharedKeySpec("browse.sortDescending", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("browse.mediaKinds", SharedKeyValueKind.StringArrayValue, True, MediaKindTokens),
        New SharedKeySpec("browse.showHiddenFiles", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("browse.includeSubfolders", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("browse.swipeLeftAction", SharedKeyValueKind.StringValue, False, {"delete", "send", "info", "off"}),
        New SharedKeySpec("browse.swipeRightAction", SharedKeyValueKind.StringValue, False, {"delete", "send", "info", "off"}),
        New SharedKeySpec("sorting.advanceAfterCopy", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("sorting.copyConflict", SharedKeyValueKind.StringValue, True, {"ask", "skip", "rename", "overwrite"}),
        New SharedKeySpec("sorting.moveConflict", SharedKeyValueKind.StringValue, True, {"ask", "skip", "rename", "overwrite"}),
        New SharedKeySpec("sorting.useTrash", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("sorting.confirmDelete", SharedKeyValueKind.StringValue, True, {"always", "permanentOnly", "never"}),
        New SharedKeySpec("viewer.letterboxExtension", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("viewer.letterboxHalo", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("viewer.letterboxHaloAnimated", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("viewer.letterboxHaloSpeed", SharedKeyValueKind.StringValue, False, {"slow", "medium", "fast"}),
        New SharedKeySpec("viewer.touchZonesEnabled", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("viewer.resumeLastPlayback", SharedKeyValueKind.BooleanValue, True),
        New SharedKeySpec("slideshow.intervalSec", SharedKeyValueKind.IntegerValue, True, minInt:=1, maxInt:=120),
        New SharedKeySpec("slideshow.backgroundMusicEnabled", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("playback.preferredAudioLanguage", SharedKeyValueKind.StringValue, True, maxLength:=12),
        New SharedKeySpec("playback.preferredSubtitleLanguage", SharedKeyValueKind.StringValue, True, maxLength:=12),
        New SharedKeySpec("playback.endAction", SharedKeyValueKind.StringValue, True, {"next", "repeatOne", "shuffle", "stop"}),
        New SharedKeySpec("playback.audioBackdrop", SharedKeyValueKind.StringValue, True, {"waveParticles", "equalizerBars", "videoBackdrop", "photos", "none"}),
        New SharedKeySpec("playback.allowOnlineAudioLookup", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("playback.controlsAutoHideSec", SharedKeyValueKind.IntegerValue, True, minInt:=1, maxInt:=15),
        New SharedKeySpec("vr.stereoMode", SharedKeyValueKind.StringValue, False, {"auto", "mono", "sbs", "ou", "anaglyphSbs", "anaglyphOu"}),
        New SharedKeySpec("vr.stereoProjection", SharedKeyValueKind.StringValue, False, {"auto", "flat", "vr180", "360"}),
        New SharedKeySpec("vr.singleEyePhoto", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("vr.showFpsOverlay", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("capture.videoFrameFormat", SharedKeyValueKind.StringValue, False, {"jpg", "png"}),
        New SharedKeySpec("storage.thumbnailSizeTier", SharedKeyValueKind.StringValue, True, {"small", "medium", "large", "xlarge"}),
        New SharedKeySpec("storage.thumbnailCacheBudgetMb", SharedKeyValueKind.IntegerValue, True, minInt:=0, maxInt:=4096),
        New SharedKeySpec("storage.decodeCacheBudgetMb", SharedKeyValueKind.IntegerValue, True, minInt:=0, maxInt:=8192),
        New SharedKeySpec("programs.enableFeedback", SharedKeyValueKind.BooleanValue, False),
        New SharedKeySpec("programs.dimClockEnabled", SharedKeyValueKind.BooleanValue, False)
    }

    Private ReadOnly SharedKeyMap As Dictionary(Of String, SharedKeySpec) =
        SharedKeys.ToDictionary(Function(spec) spec.Key, StringComparer.Ordinal)

    Friend ReadOnly Section4ExcludedPropertyNames As HashSet(Of String) = BuildSection4Exclusions()

    ' The shared view mode comes from the thumbnail panel (PanelViewMode). The separate file manager view mode is
    ' not listed: it is retained in the product extension for a same-product round trip.
    Friend ReadOnly SharedMappedPropertyNames As HashSet(Of String) = New HashSet(Of String)(StringComparer.Ordinal) From {
        NameOf(ModernViewerPreferences.ReduceMotion),
        NameOf(ModernViewerPreferences.PanelViewMode),
        NameOf(ModernViewerPreferences.IncludeVideoInNavigation),
        NameOf(ModernViewerPreferences.IncludeAudioInNavigation),
        NameOf(ModernViewerPreferences.IncludeDocumentInNavigation),
        NameOf(ModernViewerPreferences.SortOtherFiles),
        NameOf(ModernViewerPreferences.FileManagerShowHiddenFiles),
        NameOf(ModernViewerPreferences.IncludeSubfolders),
        NameOf(ModernViewerPreferences.AdvanceAfterCopy),
        NameOf(ModernViewerPreferences.NameCollisionPolicy),
        NameOf(ModernViewerPreferences.DeleteToRecycleBin),
        NameOf(ModernViewerPreferences.ConfirmDelete),
        NameOf(ModernViewerPreferences.ResumeLastPlayback),
        NameOf(ModernViewerPreferences.PreferredAudioLanguage),
        NameOf(ModernViewerPreferences.PreferredSubtitleLanguage),
        NameOf(ModernViewerPreferences.AudioEndAction),
        NameOf(ModernViewerPreferences.AudioVisualiser),
        NameOf(ModernViewerPreferences.VideoControlsHideDelaySec),
        NameOf(ModernViewerPreferences.PanelThumbnailSize),
        NameOf(ModernViewerPreferences.PanelThumbCacheMb),
        NameOf(ModernViewerPreferences.DecodeCacheMaxMb)
    }

    Private Function BuildSection4Exclusions() As HashSet(Of String)
        Dim excluded As New HashSet(Of String)(ModernViewerPreferences.PersonalDataNames, StringComparer.Ordinal)
        excluded.Add(NameOf(ModernViewerPreferences.AnimatedViaVideoFfmpegAsked))
        Return excluded
    End Function

    Friend Function ExtensionAllowlist() As IReadOnlyList(Of PropertyInfo)
        Return ModernViewerPreferences.WritableProperties().
            Where(Function(prop) Not Section4ExcludedPropertyNames.Contains(prop.Name) AndAlso
                                 Not SharedMappedPropertyNames.Contains(prop.Name)).
            ToArray()
    End Function

    Private ReadOnly ExtensionPropertyMap As Dictionary(Of String, PropertyInfo) =
        ExtensionAllowlist().ToDictionary(Function(prop) prop.Name, StringComparer.Ordinal)

    Friend Function Export(preferences As ModernViewerPreferences,
                           Optional hostState As SettingsHostState = Nothing,
                           Optional exportedAtUtc As DateTime? = Nothing) As String
        If preferences Is Nothing Then Throw New ArgumentNullException(NameOf(preferences))
        Dim source As ModernViewerPreferences = SettingsImportPlan.Clone(preferences)
        source.Normalize()

        Dim host As SettingsHostState = If(hostState Is Nothing,
            New SettingsHostState With {
                .UiLanguage = Localization.CurrentCode,
                .UiTheme = "system",
                .SlideshowIntervalSec = SettingsHostState.FromIntervalMs(Slideshow_Base_Interval_Ms)
            },
            hostState.Clone())
        host.Normalize()

        Dim stamp As DateTime = If(exportedAtUtc.HasValue, exportedAtUtc.Value.ToUniversalTime(), DateTime.UtcNow)
        Dim exportedAtText As String = stamp.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)

        Using buffer As New MemoryStream()
            Using writer As New Utf8JsonWriter(buffer, New JsonWriterOptions With {.Indented = True})
                writer.WriteStartObject()
                writer.WriteString("format", FormatId)
                writer.WriteStartObject("version")
                writer.WriteNumber("major", MajorVersion)
                writer.WriteNumber("minor", MinorVersion)
                writer.WriteEndObject()
                writer.WriteString("producer", ProducerId)
                writer.WriteString("exportedAt", exportedAtText)

                writer.WriteStartArray("excludedCategories")
                For Each category As String In CanonicalExcludedCategories
                    writer.WriteStringValue(category)
                Next
                writer.WriteEndArray()

                WriteSharedSettings(writer, source, host)
                WriteExtensions(writer, source)
                writer.WriteEndObject()
            End Using
            Return Encoding.UTF8.GetString(buffer.ToArray())
        End Using
    End Function

    Private Sub WriteSharedSettings(writer As Utf8JsonWriter, source As ModernViewerPreferences, host As SettingsHostState)
        writer.WriteStartObject("settings")
        writer.WriteString("ui.language", host.UiLanguage)
        writer.WriteString("ui.theme", host.UiTheme)
        writer.WriteBoolean("ui.reduceMotion", source.ReduceMotion)

        Dim viewMode As String = If(String.Equals(source.PanelViewMode, "list", StringComparison.OrdinalIgnoreCase), "list", "grid")
        writer.WriteString("browse.viewMode", viewMode)

        writer.WriteStartArray("browse.mediaKinds")
        writer.WriteStringValue("image")
        If source.IncludeVideoInNavigation Then writer.WriteStringValue("video")
        If source.IncludeAudioInNavigation Then writer.WriteStringValue("audio")
        If source.IncludeDocumentInNavigation Then writer.WriteStringValue("document")
        If source.SortOtherFiles Then writer.WriteStringValue("other")
        writer.WriteEndArray()

        writer.WriteBoolean("browse.showHiddenFiles", source.FileManagerShowHiddenFiles)
        writer.WriteBoolean("browse.includeSubfolders", source.IncludeSubfolders)
        writer.WriteBoolean("sorting.advanceAfterCopy", source.AdvanceAfterCopy)

        Dim conflictToken As String = ToWireConflictToken(source.NameCollisionPolicy)
        writer.WriteString("sorting.copyConflict", conflictToken)
        writer.WriteString("sorting.moveConflict", conflictToken)
        writer.WriteBoolean("sorting.useTrash", source.DeleteToRecycleBin)
        writer.WriteString("sorting.confirmDelete", source.ConfirmDelete)
        writer.WriteBoolean("viewer.resumeLastPlayback", source.ResumeLastPlayback)
        writer.WriteNumber("slideshow.intervalSec", host.SlideshowIntervalSec)
        writer.WriteString("playback.preferredAudioLanguage", BoundedLanguageCode(source.PreferredAudioLanguage))
        writer.WriteString("playback.preferredSubtitleLanguage", BoundedLanguageCode(source.PreferredSubtitleLanguage))
        writer.WriteString("playback.endAction", ToWireEndAction(source.AudioEndAction))
        writer.WriteString("playback.audioBackdrop", If(source.AudioVisualiser, "waveParticles", "none"))
        writer.WriteNumber("playback.controlsAutoHideSec", source.VideoControlsHideDelaySec)

        Dim sizeTier As String = ToWireThumbnailSizeTier(source.PanelThumbnailSize)
        If Not String.IsNullOrEmpty(sizeTier) Then writer.WriteString("storage.thumbnailSizeTier", sizeTier)

        writer.WriteNumber("storage.thumbnailCacheBudgetMb", source.PanelThumbCacheMb)
        writer.WriteNumber("storage.decodeCacheBudgetMb", source.DecodeCacheMaxMb)
        writer.WriteEndObject()
    End Sub

    Private Sub WriteExtensions(writer As Utf8JsonWriter, source As ModernViewerPreferences)
        writer.WriteStartObject("extensions")
        writer.WriteStartObject(ProducerId)
        For Each prop As PropertyInfo In ExtensionAllowlist()
            Dim val As Object = prop.GetValue(source)
            If prop.PropertyType Is GetType(Boolean) Then
                writer.WriteBoolean(prop.Name, CBool(val))
            ElseIf prop.PropertyType Is GetType(Integer) Then
                writer.WriteNumber(prop.Name, CInt(val))
            ElseIf prop.PropertyType Is GetType(Double) Then
                writer.WriteNumber(prop.Name, CDbl(val))
            ElseIf prop.PropertyType Is GetType(Single) Then
                writer.WriteNumber(prop.Name, CSng(val))
            Else
                writer.WriteString(prop.Name, If(TryCast(val, String), String.Empty))
            End If
        Next
        writer.WriteEndObject()
        writer.WriteEndObject()
    End Sub

    Friend Function ParseRoot(root As JsonElement) As SettingsDocument
        Dim formatElem As JsonElement
        If Not root.TryGetProperty("format", formatElem) OrElse formatElem.ValueKind <> JsonValueKind.String OrElse
           Not String.Equals(formatElem.GetString(), FormatId, StringComparison.Ordinal) Then
            Throw New FormatException("Unsupported settings document.")
        End If

        Dim versionElem As JsonElement
        If Not root.TryGetProperty("version", versionElem) OrElse versionElem.ValueKind <> JsonValueKind.Object Then
            Throw New FormatException("Missing or invalid settings version.")
        End If

        Dim majorElem As JsonElement
        Dim minorElem As JsonElement
        Dim major As Integer
        Dim minor As Integer
        If Not versionElem.TryGetProperty("major", majorElem) OrElse majorElem.ValueKind <> JsonValueKind.Number OrElse Not majorElem.TryGetInt32(major) OrElse major < 1 OrElse
           Not versionElem.TryGetProperty("minor", minorElem) OrElse minorElem.ValueKind <> JsonValueKind.Number OrElse Not minorElem.TryGetInt32(minor) OrElse minor < 0 Then
            Throw New FormatException("Invalid settings version fields.")
        End If
        If major > MajorVersion Then Throw New SettingsDocumentException(SettingsDocumentFault.NewerVersion)

        Dim producerElem As JsonElement
        If Not root.TryGetProperty("producer", producerElem) OrElse producerElem.ValueKind <> JsonValueKind.String Then
            Throw New FormatException("Missing producer.")
        End If
        Dim producer As String = producerElem.GetString().Trim()
        If String.IsNullOrEmpty(producer) Then Throw New FormatException("Empty producer.")

        Dim exportedAt As String = String.Empty
        Dim exportedAtElem As JsonElement
        If root.TryGetProperty("exportedAt", exportedAtElem) Then
            If exportedAtElem.ValueKind <> JsonValueKind.String Then Throw New FormatException("Invalid exportedAt.")
            exportedAt = exportedAtElem.GetString()
        End If

        Dim excludedElem As JsonElement
        If root.TryGetProperty("excludedCategories", excludedElem) Then
            If excludedElem.ValueKind <> JsonValueKind.Array Then Throw New FormatException("Invalid excludedCategories.")
            For Each item As JsonElement In excludedElem.EnumerateArray()
                If item.ValueKind <> JsonValueKind.String Then Throw New FormatException("Invalid excludedCategories entry.")
            Next
        End If

        Dim settingsElem As JsonElement
        If Not root.TryGetProperty("settings", settingsElem) OrElse settingsElem.ValueKind <> JsonValueKind.Object Then
            Throw New FormatException("Missing settings object.")
        End If

        Dim skipped As New List(Of String)()
        For Each member As JsonProperty In root.EnumerateObject()
            Select Case member.Name
                Case "format", "version", "producer", "exportedAt", "excludedCategories", "settings", "extensions"
                Case Else
                    skipped.Add(member.Name)
            End Select
        Next

        Dim model As New ModernViewerPreferences()
        Dim host As New SettingsHostState()
        Dim supplied As New HashSet(Of String)(StringComparer.Ordinal)
        Dim suppliedHost As New HashSet(Of String)(StringComparer.Ordinal)
        Dim disclosures As New List(Of String)()

        ParseSharedSettings(settingsElem, model, host, supplied, suppliedHost, skipped, disclosures)

        Dim extensionsElem As JsonElement
        If root.TryGetProperty("extensions", extensionsElem) Then
            If extensionsElem.ValueKind <> JsonValueKind.Object Then Throw New FormatException("Invalid extensions object.")
            ParseExtensions(extensionsElem, model, supplied, skipped)
        End If

        model.Normalize()
        host.Normalize()

        Return SettingsDocument.CreateFromEnvelope(model, supplied, skipped, producer, exportedAt, minor, host, suppliedHost, disclosures)
    End Function

    Private Sub ParseSharedSettings(settingsElem As JsonElement, model As ModernViewerPreferences, host As SettingsHostState,
                                    supplied As HashSet(Of String), suppliedHost As HashSet(Of String),
                                    skipped As List(Of String), disclosures As List(Of String))
        Dim hasCopyConflict As Boolean = False
        Dim copyConflictValue As String = Nothing
        Dim hasMoveConflict As Boolean = False
        Dim moveConflictValue As String = Nothing

        For Each member As JsonProperty In settingsElem.EnumerateObject()
            Dim spec As SharedKeySpec = Nothing
            If Not SharedKeyMap.TryGetValue(member.Name, spec) Then
                skipped.Add(member.Name)
                Continue For
            End If

            ValidatePrimitiveType(spec, member.Value)

            If Not spec.Supported Then
                skipped.Add(member.Name)
                Continue For
            End If

            Select Case spec.Key
                Case "ui.language"
                    Dim token As String = member.Value.GetString().Trim()
                    Dim matched As String = FindCaseInsensitiveToken(Localization.Codes, token)
                    If matched IsNot Nothing Then
                        host.UiLanguage = matched
                        suppliedHost.Add("UiLanguage")
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "ui.theme"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        host.UiTheme = matched
                        suppliedHost.Add("UiTheme")
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "ui.reduceMotion"
                    model.ReduceMotion = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.ReduceMotion))

                Case "browse.viewMode"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        model.PanelViewMode = matched
                        model.FileManagerViewMode = matched
                        supplied.Add(NameOf(ModernViewerPreferences.PanelViewMode))
                        supplied.Add(NameOf(ModernViewerPreferences.FileManagerViewMode))
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "browse.mediaKinds"
                    Dim hasVideo As Boolean = False
                    Dim hasAudio As Boolean = False
                    Dim hasDocument As Boolean = False
                    Dim hasOther As Boolean = False
                    For Each item As JsonElement In member.Value.EnumerateArray()
                        Dim kindToken As String = item.GetString().Trim()
                        Dim matched As String = FindCaseInsensitiveToken(MediaKindTokens, kindToken)
                        If matched Is Nothing Then
                            skipped.Add("browse.mediaKinds:" & kindToken)
                        Else
                            Select Case matched
                                Case "video" : hasVideo = True
                                Case "audio" : hasAudio = True
                                Case "document" : hasDocument = True
                                Case "other" : hasOther = True
                            End Select
                        End If
                    Next
                    model.IncludeVideoInNavigation = hasVideo
                    model.IncludeAudioInNavigation = hasAudio
                    model.IncludeDocumentInNavigation = hasDocument
                    model.SortOtherFiles = hasOther
                    supplied.Add(NameOf(ModernViewerPreferences.IncludeVideoInNavigation))
                    supplied.Add(NameOf(ModernViewerPreferences.IncludeAudioInNavigation))
                    supplied.Add(NameOf(ModernViewerPreferences.IncludeDocumentInNavigation))
                    supplied.Add(NameOf(ModernViewerPreferences.SortOtherFiles))

                Case "browse.showHiddenFiles"
                    model.FileManagerShowHiddenFiles = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.FileManagerShowHiddenFiles))

                Case "browse.includeSubfolders"
                    model.IncludeSubfolders = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.IncludeSubfolders))

                Case "sorting.advanceAfterCopy"
                    model.AdvanceAfterCopy = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.AdvanceAfterCopy))

                Case "sorting.copyConflict"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        hasCopyConflict = True
                        copyConflictValue = FromWireConflictToken(matched)
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "sorting.moveConflict"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        hasMoveConflict = True
                        moveConflictValue = FromWireConflictToken(matched)
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "sorting.useTrash"
                    model.DeleteToRecycleBin = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.DeleteToRecycleBin))

                Case "sorting.confirmDelete"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        model.ConfirmDelete = matched
                        supplied.Add(NameOf(ModernViewerPreferences.ConfirmDelete))
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "viewer.resumeLastPlayback"
                    model.ResumeLastPlayback = member.Value.GetBoolean()
                    supplied.Add(NameOf(ModernViewerPreferences.ResumeLastPlayback))

                Case "slideshow.intervalSec"
                    Dim clamped As Integer = ClampAndDiscloseInt(spec, member.Value.GetInt64(), disclosures)
                    host.SlideshowIntervalSec = clamped
                    suppliedHost.Add("SlideshowIntervalSec")

                Case "playback.preferredAudioLanguage"
                    Dim lang As String = member.Value.GetString().Trim()
                    If lang.Length <= spec.MaxLength Then
                        model.PreferredAudioLanguage = lang
                        supplied.Add(NameOf(ModernViewerPreferences.PreferredAudioLanguage))
                    Else
                        model.PreferredAudioLanguage = lang.Substring(0, spec.MaxLength)
                        supplied.Add(NameOf(ModernViewerPreferences.PreferredAudioLanguage))
                        disclosures.Add(spec.Key & ": " & SettingsImportPlan.Shown(lang) & " -> " & model.PreferredAudioLanguage)
                    End If

                Case "playback.preferredSubtitleLanguage"
                    Dim lang As String = member.Value.GetString().Trim()
                    If lang.Length <= spec.MaxLength Then
                        model.PreferredSubtitleLanguage = lang
                        supplied.Add(NameOf(ModernViewerPreferences.PreferredSubtitleLanguage))
                    Else
                        model.PreferredSubtitleLanguage = lang.Substring(0, spec.MaxLength)
                        supplied.Add(NameOf(ModernViewerPreferences.PreferredSubtitleLanguage))
                        disclosures.Add(spec.Key & ": " & SettingsImportPlan.Shown(lang) & " -> " & model.PreferredSubtitleLanguage)
                    End If

                Case "playback.endAction"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If String.Equals(matched, "next", StringComparison.Ordinal) Then
                        model.AudioEndAction = "next"
                        supplied.Add(NameOf(ModernViewerPreferences.AudioEndAction))
                    ElseIf String.Equals(matched, "stop", StringComparison.Ordinal) Then
                        model.AudioEndAction = "stay"
                        supplied.Add(NameOf(ModernViewerPreferences.AudioEndAction))
                    ElseIf String.Equals(matched, "repeatOne", StringComparison.Ordinal) Then
                        model.AudioEndAction = "repeat"
                        supplied.Add(NameOf(ModernViewerPreferences.AudioEndAction))
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "playback.audioBackdrop"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If String.Equals(matched, "waveParticles", StringComparison.Ordinal) Then
                        model.AudioVisualiser = True
                        supplied.Add(NameOf(ModernViewerPreferences.AudioVisualiser))
                    ElseIf String.Equals(matched, "none", StringComparison.Ordinal) Then
                        model.AudioVisualiser = False
                        supplied.Add(NameOf(ModernViewerPreferences.AudioVisualiser))
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "playback.controlsAutoHideSec"
                    model.VideoControlsHideDelaySec = ClampAndDiscloseInt(spec, member.Value.GetInt64(), disclosures)
                    supplied.Add(NameOf(ModernViewerPreferences.VideoControlsHideDelaySec))

                Case "storage.thumbnailSizeTier"
                    Dim matched As String = FindCaseInsensitiveToken(spec.AllowedTokens, member.Value.GetString().Trim())
                    If matched IsNot Nothing Then
                        model.PanelThumbnailSize = FromWireThumbnailSizeTier(matched)
                        supplied.Add(NameOf(ModernViewerPreferences.PanelThumbnailSize))
                    Else
                        skipped.Add(spec.Key)
                    End If

                Case "storage.thumbnailCacheBudgetMb"
                    model.PanelThumbCacheMb = ClampAndDiscloseInt(spec, member.Value.GetInt64(), disclosures)
                    supplied.Add(NameOf(ModernViewerPreferences.PanelThumbCacheMb))

                Case "storage.decodeCacheBudgetMb"
                    model.DecodeCacheMaxMb = ClampAndDiscloseInt(spec, member.Value.GetInt64(), disclosures)
                    supplied.Add(NameOf(ModernViewerPreferences.DecodeCacheMaxMb))
            End Select
        Next

        If hasMoveConflict Then
            model.NameCollisionPolicy = moveConflictValue
            supplied.Add(NameOf(ModernViewerPreferences.NameCollisionPolicy))
            If hasCopyConflict AndAlso Not String.Equals(copyConflictValue, moveConflictValue, StringComparison.Ordinal) Then
                skipped.Add("sorting.copyConflict")
            End If
        ElseIf hasCopyConflict Then
            model.NameCollisionPolicy = copyConflictValue
            supplied.Add(NameOf(ModernViewerPreferences.NameCollisionPolicy))
        End If
    End Sub

    Private Sub ParseExtensions(extensionsElem As JsonElement, model As ModernViewerPreferences,
                                supplied As HashSet(Of String), skipped As List(Of String))
        For Each productEntry As JsonProperty In extensionsElem.EnumerateObject()
            If Not String.Equals(productEntry.Name, ProducerId, StringComparison.Ordinal) Then
                skipped.Add("extensions." & productEntry.Name)
                Continue For
            End If

            If productEntry.Value.ValueKind <> JsonValueKind.Object Then
                Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, "extensions." & ProducerId)
            End If

            For Each member As JsonProperty In productEntry.Value.EnumerateObject()
                Dim prop As PropertyInfo = Nothing
                If Not ExtensionPropertyMap.TryGetValue(member.Name, prop) Then
                    skipped.Add("extensions." & ProducerId & "." & member.Name)
                    Continue For
                End If

                Dim fqKey As String = "extensions." & ProducerId & "." & member.Name
                If prop.PropertyType Is GetType(Boolean) Then
                    If member.Value.ValueKind <> JsonValueKind.True AndAlso member.Value.ValueKind <> JsonValueKind.False Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, fqKey)
                    End If
                    prop.SetValue(model, member.Value.GetBoolean())
                ElseIf prop.PropertyType Is GetType(Integer) Then
                    Dim raw As Long
                    If member.Value.ValueKind <> JsonValueKind.Number OrElse Not member.Value.TryGetInt64(raw) Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, fqKey)
                    End If
                    Dim clamped As Integer = CInt(Math.Max(CLng(Integer.MinValue), Math.Min(CLng(Integer.MaxValue), raw)))
                    prop.SetValue(model, clamped)
                ElseIf prop.PropertyType Is GetType(Double) Then
                    Dim raw As Double
                    If member.Value.ValueKind <> JsonValueKind.Number OrElse Not member.Value.TryGetDouble(raw) OrElse
                       Double.IsNaN(raw) OrElse Double.IsInfinity(raw) Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, fqKey)
                    End If
                    prop.SetValue(model, raw)
                ElseIf prop.PropertyType Is GetType(Single) Then
                    Dim raw As Single
                    If member.Value.ValueKind <> JsonValueKind.Number OrElse Not member.Value.TryGetSingle(raw) OrElse
                       Single.IsNaN(raw) OrElse Single.IsInfinity(raw) Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, fqKey)
                    End If
                    prop.SetValue(model, raw)
                Else
                    If member.Value.ValueKind <> JsonValueKind.String Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, fqKey)
                    End If
                    prop.SetValue(model, member.Value.GetString())
                End If
                supplied.Add(prop.Name)
            Next
        Next
    End Sub

    Private Sub ValidatePrimitiveType(spec As SharedKeySpec, value As JsonElement)
        Select Case spec.Kind
            Case SharedKeyValueKind.BooleanValue
                If value.ValueKind <> JsonValueKind.True AndAlso value.ValueKind <> JsonValueKind.False Then
                    Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, spec.Key)
                End If
            Case SharedKeyValueKind.IntegerValue
                Dim ignored As Long
                If value.ValueKind <> JsonValueKind.Number OrElse Not value.TryGetInt64(ignored) Then
                    Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, spec.Key)
                End If
            Case SharedKeyValueKind.StringValue
                If value.ValueKind <> JsonValueKind.String Then
                    Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, spec.Key)
                End If
            Case SharedKeyValueKind.StringArrayValue
                If value.ValueKind <> JsonValueKind.Array Then
                    Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, spec.Key)
                End If
                For Each item As JsonElement In value.EnumerateArray()
                    If item.ValueKind <> JsonValueKind.String Then
                        Throw New SettingsDocumentException(SettingsDocumentFault.InvalidType, spec.Key)
                    End If
                Next
        End Select
    End Sub

    Private Function ClampAndDiscloseInt(spec As SharedKeySpec, raw As Long, disclosures As List(Of String)) As Integer
        Dim clamped As Integer = CInt(Math.Max(CLng(spec.MinInt), Math.Min(CLng(spec.MaxInt), raw)))
        If CLng(clamped) <> raw Then
            disclosures.Add(spec.Key & ": " & raw.ToString(CultureInfo.InvariantCulture) & " -> " & clamped.ToString(CultureInfo.InvariantCulture))
        End If
        Return clamped
    End Function

    Private Function FindCaseInsensitiveToken(allowed As String(), candidate As String) As String
        If allowed Is Nothing OrElse candidate Is Nothing Then Return Nothing
        For Each optionToken As String In allowed
            If String.Equals(optionToken, candidate, StringComparison.OrdinalIgnoreCase) Then Return optionToken
        Next
        Return Nothing
    End Function

    Private Function BoundedLanguageCode(value As String) As String
        Dim trimmed As String = If(value, String.Empty).Trim()
        If trimmed.Length <= 12 Then Return trimmed
        Return trimmed.Substring(0, 12)
    End Function

    Private Function ToWireConflictToken(policy As String) As String
        If String.Equals(policy, "replace", StringComparison.OrdinalIgnoreCase) Then Return "overwrite"
        Select Case If(policy, "ask").Trim().ToLowerInvariant()
            Case "skip", "rename", "overwrite"
                Return policy.Trim().ToLowerInvariant()
            Case Else
                Return "ask"
        End Select
    End Function

    Private Function FromWireConflictToken(token As String) As String
        If String.Equals(token, "overwrite", StringComparison.OrdinalIgnoreCase) Then Return "replace"
        Return token.ToLowerInvariant()
    End Function

    Private Function ToWireEndAction(action As String) As String
        Select Case If(action, "next").Trim().ToLowerInvariant()
            Case "stay" : Return "stop"
            Case "repeat" : Return "repeatOne"
            Case Else : Return "next"
        End Select
    End Function

    Private Function ToWireThumbnailSizeTier(size As Integer) As String
        Select Case size
            Case 96 : Return "small"
            Case 128 : Return "medium"
            Case 192 : Return "large"
            Case 256 : Return "xlarge"
            Case Else : Return String.Empty
        End Select
    End Function

    Private Function FromWireThumbnailSizeTier(token As String) As Integer
        Select Case token.ToLowerInvariant()
            Case "small" : Return 96
            Case "medium" : Return 128
            Case "large" : Return 192
            Case "xlarge" : Return 256
            Case Else : Return 0
        End Select
    End Function

End Module
#End If
