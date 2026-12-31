Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports Xunit

#If Not NETFRAMEWORK Then
''' <summary>
''' Ticket 103 (audit 057.S15-1): an imported profile used to keep the archive, remote
''' cache and credential limits exactly as written, because Normalize() did not cover them
''' while the registry loader bounded the very same values. Pure tests - no registry.
''' </summary>
Public Class ImportedSettingsLimitsTests

    Private Class Limit
        Public ReadOnly Name As String
        Public ReadOnly Minimum As Integer
        Public ReadOnly Maximum As Integer
        Public ReadOnly Getter As Func(Of ModernViewerPreferences, Integer)

        Public Sub New(name As String, minimum As Integer, maximum As Integer, getter As Func(Of ModernViewerPreferences, Integer))
            Me.Name = name
            Me.Minimum = minimum
            Me.Maximum = maximum
            Me.Getter = getter
        End Sub
    End Class

    Private Shared Function Limits() As List(Of Limit)
        Return New List(Of Limit) From {
            New Limit("ArchiveCacheMaxMb", ModernViewerPreferences.ArchiveCacheMaxMbMin, ModernViewerPreferences.ArchiveCacheMaxMbMax, Function(p) p.ArchiveCacheMaxMb),
            New Limit("ArchiveMaxEntryMb", ModernViewerPreferences.ArchiveMaxEntryMbMin, ModernViewerPreferences.ArchiveMaxEntryMbMax, Function(p) p.ArchiveMaxEntryMb),
            New Limit("ArchiveMaxEntries", ModernViewerPreferences.ArchiveMaxEntriesMin, ModernViewerPreferences.ArchiveMaxEntriesMax, Function(p) p.ArchiveMaxEntries),
            New Limit("RemoteCacheMaxMb", ModernViewerPreferences.RemoteCacheMaxMbMin, ModernViewerPreferences.RemoteCacheMaxMbMax, Function(p) p.RemoteCacheMaxMb),
            New Limit("SecureRememberMinutes", ModernViewerPreferences.SecureRememberMinutesMin, ModernViewerPreferences.SecureRememberMinutesMax, Function(p) p.SecureRememberMinutes),
            New Limit("TextPreviewMaxKb", ModernViewerPreferences.TextPreviewMaxKbMin, ModernViewerPreferences.TextPreviewMaxKbMax, Function(p) p.TextPreviewMaxKb)
        }
    End Function

    Private Shared Function Probes(limit As Limit) As Integer()
        Return New Integer() {Integer.MinValue, -1, 0, limit.Minimum - 1, limit.Minimum, limit.Maximum, limit.Maximum + 1, Integer.MaxValue}
    End Function

    Friend Shared Function JsonWith(name As String, value As Integer) As String
        Return "{""SchemaVersion"":1,""Preferences"":{""" & name & """:" & value.ToString(CultureInfo.InvariantCulture) & "}}"
    End Function

    Friend Shared Function JsonWithString(name As String, value As String) As String
        Dim token As String = If(value Is Nothing, "null", """" & value & """")
        Return "{""SchemaVersion"":1,""Preferences"":{""" & name & """:" & token & "}}"
    End Function

    Private Shared Function Expected(limit As Limit, value As Integer) As Integer
        ' What the registry loader produces for the same stored text.
        Return Utils.ParseIntSetting(value.ToString(CultureInfo.InvariantCulture), limit.Minimum, limit.Minimum, limit.Maximum)
    End Function

    <Fact>
    Public Sub Normalize_bounds_every_limit_the_same_way_the_registry_loader_does()
        For Each limit As Limit In Limits()
            For Each value As Integer In Probes(limit)
                Dim p As New ModernViewerPreferences()
                p.GetType().GetProperty(limit.Name).SetValue(p, value)
                p.Normalize()
                Assert.Equal(Expected(limit, value), limit.Getter(p))
            Next
        Next
    End Sub

    <Fact>
    Public Sub FromJson_bounds_every_limit()
        For Each limit As Limit In Limits()
            For Each value As Integer In Probes(limit)
                Dim p As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWith(limit.Name, value))
                Assert.Equal(Expected(limit, value), limit.Getter(p))
            Next
        Next
    End Sub

    <Fact>
    Public Sub CopyFrom_followed_by_Normalize_bounds_every_limit()
        For Each limit As Limit In Limits()
            For Each value As Integer In Probes(limit)
                Dim imported As New ModernViewerPreferences()
                imported.GetType().GetProperty(limit.Name).SetValue(imported, value)
                Dim live As New ModernViewerPreferences()
                live.CopyFrom(imported)
                live.Normalize()
                Assert.Equal(Expected(limit, value), limit.Getter(live))
            Next
        Next
    End Sub

    <Fact>
    Public Sub Explicit_zero_is_kept_only_where_zero_is_supported()
        Dim p As New ModernViewerPreferences() With {.SecureRememberMinutes = 0, .ArchiveCacheMaxMb = 0}
        p.Normalize()
        Assert.Equal(0, p.SecureRememberMinutes)                                   ' 0 = until the program closes
        Assert.Equal(ModernViewerPreferences.ArchiveCacheMaxMbMin, p.ArchiveCacheMaxMb) ' 0 would disable eviction
    End Sub

    <Fact>
    Public Sub Negative_credential_timeout_no_longer_means_no_expiry()
        Dim p As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWith("SecureRememberMinutes", -5))
        Assert.Equal(0, p.SecureRememberMinutes)
        Assert.True(p.SecureRememberMinutes >= 0)
    End Sub

    <Theory>
    <InlineData("always", "always")>
    <InlineData("permanentOnly", "permanentOnly")>
    <InlineData("never", "never")>
    <InlineData("NEVER", "never")>
    <InlineData("sometimes", "always")>
    <InlineData("", "always")>
    <InlineData(Nothing, "always")>
    Public Sub ConfirmDelete_keeps_every_choice_and_falls_back_to_always(stored As String, expectedValue As String)
        Dim p As New ModernViewerPreferences() With {.ConfirmDelete = stored}
        p.Normalize()
        Assert.Equal(expectedValue, p.ConfirmDelete)
        ' The safety fallback of DeletePolicy agrees with what the window will now show.
        Assert.Equal(DeletePolicy.ShouldConfirm(expectedValue, Nothing), DeletePolicy.ShouldConfirm(p.ConfirmDelete, Nothing))
    End Sub

    <Fact>
    Public Sub FromJson_preserves_the_owners_explicit_never_choice()
        Dim p As ModernViewerPreferences = ModernViewerPreferences.FromJson(
            "{""SchemaVersion"":1,""Preferences"":{""ConfirmDelete"":""never""}}")
        Assert.Equal("never", p.ConfirmDelete)
    End Sub

    <Fact>
    Public Sub Normalize_is_idempotent_for_extreme_values()
        Dim p As New ModernViewerPreferences() With {
            .ArchiveCacheMaxMb = Integer.MaxValue, .ArchiveMaxEntryMb = Integer.MinValue,
            .ArchiveMaxEntries = -1, .RemoteCacheMaxMb = 0, .SecureRememberMinutes = Integer.MaxValue,
            .ConfirmDelete = "bogus"}
        p.Normalize()
        Dim first As String = p.ExportJson(True)
        p.Normalize()
        Assert.Equal(first, p.ExportJson(True))
    End Sub

    <Fact>
    Public Sub Export_then_import_agrees_with_the_normalized_values()
        Dim p As New ModernViewerPreferences() With {.ArchiveMaxEntries = Integer.MaxValue, .SecureRememberMinutes = -9}
        Dim reloaded As ModernViewerPreferences = ModernViewerPreferences.FromJson(p.ExportJson())
        Assert.Equal(ModernViewerPreferences.ArchiveMaxEntriesMax, reloaded.ArchiveMaxEntries)
        Assert.Equal(0, reloaded.SecureRememberMinutes)
        Assert.Equal(p.ArchiveMaxEntries, reloaded.ArchiveMaxEntries)
    End Sub

    <Fact>
    Public Sub Every_integer_and_choice_property_is_covered_by_Normalize()
        ' Guards the next property someone adds to Load() and forgets in Normalize().
        Dim covered As New HashSet(Of String)(Limits().ConvertAll(Function(l) l.Name))
        Dim p As New ModernViewerPreferences()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            If prop.PropertyType <> GetType(Integer) Then Continue For
            Dim original As Object = prop.GetValue(p)
            prop.SetValue(p, Integer.MaxValue)
            p.Normalize()
            Dim after As Integer = CInt(prop.GetValue(p))
            Assert.True(after <> Integer.MaxValue, prop.Name & " keeps Integer.MaxValue through Normalize()")
            prop.SetValue(p, original)
        Next
        Assert.NotEmpty(covered)
    End Sub

    ' Friend so SettingsRegistryParityTests can reuse the same fixtures: the registry
    ' parity test and these pure tests must not keep two inventories that can drift.

    Friend Structure ChoiceSpec
        Public ReadOnly Name As String
        Public ReadOnly DefaultValue As String
        Public ReadOnly Allowed As String()
        Public Sub New(name As String, defaultValue As String, ParamArray allowed As String())
            Me.Name = name
            Me.DefaultValue = defaultValue
            Me.Allowed = allowed
        End Sub
    End Structure

    Friend Shared Function ChoiceSpecs() As List(Of ChoiceSpec)
        Return New List(Of ChoiceSpec) From {
            New ChoiceSpec("NameCollisionPolicy", "ask", "ask", "skip", "rename", "replace"),
            New ChoiceSpec("AfterFileOperation", "next", "next", "stay", "closeIfEmpty"),
            New ChoiceSpec("ConfirmDelete", "always", "always", "permanentOnly", "never"),
            New ChoiceSpec("NewImageScaleMode", "fit", "fit", "actual", "perFolder"),
            New ChoiceSpec("RecipientsOverlayPosition", "topLeft", "topLeft", "topRight", "bottomLeft", "bottomRight"),
            New ChoiceSpec("SlideshowRandomOrder", "natural", "natural", "random", "shuffleCycle"),
            New ChoiceSpec("SlideshowUiMode", "none", "none", "toolbar", "toolbarAndStatus"),
            New ChoiceSpec("VideoSingleClickAction", "pauseResume", "pauseResume", "nextFile"),
            New ChoiceSpec("VideoEndAction", "stay", "stay", "nextFile", "repeat"),
            New ChoiceSpec("GesturesTriggerButton", "Right", "Right", "Left", "Middle"),
            New ChoiceSpec("AudioEndAction", "next", "next", "stay", "repeat"),
            New ChoiceSpec("StartupOpenMode", "home", "home", "lastFolder", "lastFile"),
            New ChoiceSpec("PanelViewMode", "grid", "grid", "list"),
            New ChoiceSpec("FileManagerViewMode", "grid", "grid", "list"),
            New ChoiceSpec("FileManagerContentMode", "media", "media", "documents", "all"),
            New ChoiceSpec("FilesPaneModeA", "details", "details", "list", "thumbs"),
            New ChoiceSpec("FilesPaneModeB", "details", "details", "list", "thumbs"),
            New ChoiceSpec("FileManagerNonMediaOpenAction", "default", "default", "openWith"),
            New ChoiceSpec("ChromeSize", "medium", "medium", "small", "large", "adaptive", "touch"),
            New ChoiceSpec("DocumentFullscreenChrome", "auto", "auto", "visible"),
            New ChoiceSpec("PdfLayout", "single", "single", "continuous", "spread"),
            New ChoiceSpec("PdfSpreadDirection", "document", "document", "ltr", "rtl"),
            New ChoiceSpec("PdfZoom", "fitPage", "fitPage", "fitWidth", "actual", "manual"),
            New ChoiceSpec("PdfColorMode", "original", "original", "night", "sepia"),
            New ChoiceSpec("PdfSearchScope", "whole", "whole", "page"),
            New ChoiceSpec("PdfRenderQuality", "automatic", "automatic", "fast", "high"),
            New ChoiceSpec("EpubLayout", "continuous", "continuous", "paginated"),
            New ChoiceSpec("EpubTheme", "system", "system", "light", "dark", "sepia", "black"),
            New ChoiceSpec("EpubAlignment", "book", "book", "left", "justify"),
            New ChoiceSpec("EpubHyphenation", "book", "book", "on", "off"),
            New ChoiceSpec("EpubSearchScope", "whole", "whole", "chapter"),
            New ChoiceSpec("HtmlPresentation", "original", "original", "reader"),
            New ChoiceSpec("HtmlTheme", "system", "system", "light", "dark", "sepia", "black"),
            New ChoiceSpec("HtmlExternalLinks", "ask", "ask", "block"),
            New ChoiceSpec("TextTheme", "system", "system", "light", "dark", "sepia", "black"),
            New ChoiceSpec("TextMarkdownPresentation", "source", "source", "rendered"),
            New ChoiceSpec("TextTranslationScope", "selection_or_buffer", "selection_or_buffer", "file"),
            New ChoiceSpec("DocumentProcessingMode", "browser", "browser", "convert", "local"),
            New ChoiceSpec("DocumentOcrMode", "auto", "auto", "force"),
            New ChoiceSpec("DocumentResultDestination", "browser", "browser", "viewer"),
            New ChoiceSpec("DocumentConvertShowHereChoice", "ask", "ask", "accepted", "declined")
        }
    End Function

    <Fact>
    Public Sub All_string_choice_properties_normalize_invalid_and_cased_tokens_correctly()
        For Each spec As ChoiceSpec In ChoiceSpecs()
            Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(spec.Name)
            Assert.NotNull(prop)

            ' Invalid values fallback to default
            Dim p As New ModernViewerPreferences()
            prop.SetValue(p, "INVALID_TOKEN_XYZ")
            p.Normalize()
            Assert.Equal(spec.DefaultValue, CStr(prop.GetValue(p)))

            ' Empty value fallback
            prop.SetValue(p, "")
            p.Normalize()
            Assert.Equal(spec.DefaultValue, CStr(prop.GetValue(p)))

            ' Each valid choice is preserved (case-insensitively mapped to canonical casing)
            For Each choice As String In spec.Allowed
                prop.SetValue(p, choice.ToUpperInvariant())
                p.Normalize()
                Assert.Equal(choice, CStr(prop.GetValue(p)))
            Next
        Next
    End Sub

    Friend Structure NumericSpec
        Public ReadOnly Name As String
        Public ReadOnly Min As Integer
        Public ReadOnly Max As Integer
        Public Sub New(name As String, min As Integer, max As Integer)
            Me.Name = name
            Me.Min = min
            Me.Max = max
        End Sub
    End Structure

    ''' <summary>Plain-clamp integers, written with literals of their own - NOT with the
    ''' production constants (103: the same constants must not be their own oracle). The
    ''' two properties with a bespoke policy (InterfaceScalePercent, PanelThumbnailSize)
    ''' are in Special_numeric_properties_follow_their_exact_snapping_rules.</summary>
    Friend Shared Function NumericSpecs() As List(Of NumericSpec)
        Return New List(Of NumericSpec) From {
            New NumericSpec("RecipientsOverlayWidth", 180, 520),
            New NumericSpec("RecipientsOverlayFontSize", 9, 18),
            New NumericSpec("ChromeScalePercent", 30, 300),
            New NumericSpec("ChromeOpacityPercent", 0, 100),
            New NumericSpec("ChromeCornerRadius", 0, 16),
            New NumericSpec("RecipientsOverlayOpacity", 40, 100),
            New NumericSpec("RecipientsOverlayVisibleRows", 3, 11),
            New NumericSpec("RecipientsOverlayCustomX", -32768, 32767),
            New NumericSpec("RecipientsOverlayCustomY", -32768, 32767),
            New NumericSpec("VideoControlsHideDelaySec", 1, 15),
            New NumericSpec("SeekShortSec", 1, 600),
            New NumericSpec("SeekMediumSec", 1, 600),
            New NumericSpec("SeekLongSec", 1, 600),
            New NumericSpec("HideCursorAfterSec", 0, 30),
            New NumericSpec("SleepTimerMinutes", 0, 180),
            New NumericSpec("RecentFilesLimit", 0, 200),
            New NumericSpec("RecentFoldersLimit", 0, 200),
            New NumericSpec("BackgroundPreloadBufferSize", 1, 20),
            New NumericSpec("OcrDiskCacheMaxMb", 0, 1024),
            New NumericSpec("DecodeCacheMaxMb", 0, 8192),
            New NumericSpec("PanelThumbCacheMb", 0, 4096),
            New NumericSpec("ArchiveCacheMaxMb", 100, 16384),
            New NumericSpec("ArchiveMaxEntryMb", 16, 4096),
            New NumericSpec("ArchiveMaxEntries", 100, 100000),
            New NumericSpec("RemoteCacheMaxMb", 100, 16384),
            New NumericSpec("SecureRememberMinutes", 0, 480),
            New NumericSpec("TextPreviewMaxKb", 64, 65536),
            New NumericSpec("PdfZoomPercent", 25, 800),
            New NumericSpec("PdfPanelWidth", 120, 640),
            New NumericSpec("PdfRenderCacheMb", 32, 512),
            New NumericSpec("PdfPrefetchPages", 0, 3),
            New NumericSpec("EpubFontSize", 10, 48),
            New NumericSpec("EpubHorizontalMargin", 0, 96),
            New NumericSpec("EpubTocDepth", 1, 32),
            New NumericSpec("DocumentMemoryCacheMb", 64, 1024),
            New NumericSpec("DocumentDiskCacheMb", 0, 4096),
            New NumericSpec("HtmlFontSize", 10, 48),
            New NumericSpec("HtmlMargin", 0, 96),
            New NumericSpec("HtmlZoom", 25, 500),
            New NumericSpec("HtmlHistoryLimit", 0, 2000),
            New NumericSpec("HtmlSnapshotCacheMb", 32, 256),
            New NumericSpec("TextTabWidth", 1, 16),
            New NumericSpec("TextReadWindowMb", 1, 16),
            New NumericSpec("TextEditingMaxMb", 1, 100),
            New NumericSpec("TextRecoveryIntervalSeconds", 10, 300),
            New NumericSpec("TextBackupVersions", 1, 10),
            New NumericSpec("DocumentJobTimeoutMinutes", 1, 240),
            New NumericSpec("DocumentResultCacheMb", 128, 8192),
            New NumericSpec("DocumentResultRetentionDays", 1, 90),
            New NumericSpec("DocumentPaidCostLimit", 0, 1000),
            New NumericSpec("GesturesThreshold", 15, 60)
        }
    End Function

    <Fact>
    Public Sub All_persisted_numeric_properties_clamp_to_their_valid_ranges()
        For Each spec As NumericSpec In NumericSpecs()
            Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(spec.Name)
            Assert.NotNull(prop)

            ' Test below min
            Dim p As New ModernViewerPreferences()
            prop.SetValue(p, spec.Min - 10)
            p.Normalize()
            Assert.Equal(spec.Min, CInt(prop.GetValue(p)))

            ' Test above max
            prop.SetValue(p, spec.Max + 10)
            p.Normalize()
            Assert.Equal(spec.Max, CInt(prop.GetValue(p)))

            ' Test MinValue
            prop.SetValue(p, Integer.MinValue)
            p.Normalize()
            Assert.Equal(spec.Min, CInt(prop.GetValue(p)))

            ' Test MaxValue
            prop.SetValue(p, Integer.MaxValue)
            p.Normalize()
            Assert.Equal(spec.Max, CInt(prop.GetValue(p)))
        Next
    End Sub

    <Fact>
    Public Sub Special_numeric_properties_follow_their_exact_snapping_rules()
        ' InterfaceScalePercent: 0 is allowed, otherwise clamped between 90 and 150
        Dim p As New ModernViewerPreferences()
        p.InterfaceScalePercent = 0
        p.Normalize()
        Assert.Equal(0, p.InterfaceScalePercent)

        p.InterfaceScalePercent = 50
        p.Normalize()
        Assert.Equal(90, p.InterfaceScalePercent)

        p.InterfaceScalePercent = 200
        p.Normalize()
        Assert.Equal(150, p.InterfaceScalePercent)

        ' PanelThumbnailSize: 0 is allowed, otherwise snapped to nearest tier {96, 128, 192, 256}
        p.PanelThumbnailSize = 0
        p.Normalize()
        Assert.Equal(0, p.PanelThumbnailSize)

        p.PanelThumbnailSize = 100
        p.Normalize()
        Assert.Equal(96, p.PanelThumbnailSize)

        p.PanelThumbnailSize = 150
        p.Normalize()
        Assert.Equal(128, p.PanelThumbnailSize)

        p.PanelThumbnailSize = 220
        p.Normalize()
        Assert.Equal(192, p.PanelThumbnailSize)

        p.PanelThumbnailSize = 300
        p.Normalize()
        Assert.Equal(256, p.PanelThumbnailSize)
    End Sub

    <Fact>
    Public Sub CopyFrom_faithfully_copies_every_single_property_without_changing_identity()
        Dim source As New ModernViewerPreferences() With {
            .NameCollisionPolicy = "rename",
            .AfterFileOperation = "stay",
            .AdvanceAfterCopy = False,
            .AutoAcceptLiveCast = True,
            .DeleteToRecycleBin = False,
            .ConfirmDelete = "never",
            .CreateMissingDestination = False,
            .IncludeSubfolders = True,
            .IncludedExtensions = "[""jpg"", ""png""]",
            .InterfaceScalePercent = 120,
            .InterfaceScaleRelativePercent = 110,
            .NewImageScaleMode = "actual",
            .ReduceMotion = True,
            .RecipientsOverlayPosition = "bottomRight",
            .RecipientsOverlayWidth = 300,
            .RecipientsOverlayFontSize = 14,
            .RecipientsOverlayOpacity = 90,
            .RecipientsOverlayVisibleRows = 8,
            .SlideshowRandomOrder = "random",
            .StopSlideshowOnManualNavigation = False,
            .SlideshowUiMode = "toolbar",
            .VideoAutoplay = False,
            .PreloadVideoDriver = False,
            .IncludeVideoInNavigation = False,
            .RememberVideoPosition = False,
            .VideoControlsHideDelaySec = 5,
            .SeekShortSec = 4,
            .SeekMediumSec = 12,
            .SeekLongSec = 90,
            .HideCursorAfterSec = 7,
            .ShowVideoControlsWhenPaused = False,
            .VideoSingleClickAction = "nextFile",
            .VideoEndAction = "repeat",
            .PreferredAudioLanguage = "eng",
            .PreferredSubtitleLanguage = "fra",
            .AudioEndAction = "repeat",
            .IncludeAudioInNavigation = False,
            .IncludeDocumentInNavigation = True,
            .AudioControlsAlwaysVisible = False,
            .AudioVisualiser = False,
            .SleepTimerMinutes = 45,
            .StartupOpenMode = "lastFile",
            .ResumeLastPlayback = True,
            .BackgroundPreload = False,
            .BackgroundPreloadBufferSize = 10,
            .AllowNewWindows = True,
            .RecentFilesLimit = 75,
            .RecentFoldersLimit = 150,
            .OcrDiskCacheMaxMb = 500,
            .DecodeCacheMaxMb = 1024,
            .AnimatedViaVideo = False,
            .AnimatedViaVideoFfmpegAsked = True,
            .PanelViewMode = "list",
            .PanelThumbnailSize = 192,
            .PanelThumbCacheMb = 512,
            .ArchiveCacheMaxMb = 4096,
            .ArchiveMaxEntryMb = 1024,
            .ArchiveMaxEntries = 50000,
            .RemoteCacheMaxMb = 2048,
            .SecureIncludeInNavigation = False,
            .SecureRememberMinutes = 30,
            .SecureShowTrueName = False,
            .CustomHotkeysJson = "{""F1"":""Help""}",
            .GesturesEnabled = False,
            .GesturesTriggerButton = "Left",
            .GesturesThreshold = 40,
            .GesturesShowHud = False,
            .GesturesShowTrail = False,
            .GesturesMapJson = "{""LU"":""NextFile""}",
            .FolderZoomHistory = "[{""Path"":""C:\\"", ""Factor"":1.5}]",
            .VideoPositionHistory = "[{""Path"":""C:\\a.mp4"", ""Position"":0.5}]"
        }

        Dim dest As New ModernViewerPreferences()
        Dim destRef As ModernViewerPreferences = dest
        dest.CopyFrom(source)

        Assert.Same(destRef, dest)
        Assert.Equal(source.ExportJson(True), dest.ExportJson(True))
    End Sub

    ' ----------------------------- 103 re-audit: independent oracle and full coverage ----

    <Fact>
    Public Sub The_shared_limit_constants_match_the_documented_policy()
        Assert.Equal(100, ModernViewerPreferences.ArchiveCacheMaxMbMin)
        Assert.Equal(16384, ModernViewerPreferences.ArchiveCacheMaxMbMax)
        Assert.Equal(16, ModernViewerPreferences.ArchiveMaxEntryMbMin)
        Assert.Equal(4096, ModernViewerPreferences.ArchiveMaxEntryMbMax)
        Assert.Equal(100, ModernViewerPreferences.ArchiveMaxEntriesMin)
        Assert.Equal(100000, ModernViewerPreferences.ArchiveMaxEntriesMax)
        Assert.Equal(100, ModernViewerPreferences.RemoteCacheMaxMbMin)
        Assert.Equal(16384, ModernViewerPreferences.RemoteCacheMaxMbMax)
        Assert.Equal(0, ModernViewerPreferences.SecureRememberMinutesMin)
        Assert.Equal(480, ModernViewerPreferences.SecureRememberMinutesMax)
        Assert.Equal(64, ModernViewerPreferences.TextPreviewMaxKbMin)
        Assert.Equal(65536, ModernViewerPreferences.TextPreviewMaxKbMax)
    End Sub

    <Fact>
    Public Sub FromJson_clamps_every_plain_clamp_property_at_min1_min_max_max1_and_both_extremes()
        For Each spec As NumericSpec In NumericSpecs()
            Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(spec.Name)
            For Each raw As Integer In {Integer.MinValue, spec.Min - 1, spec.Min, spec.Max, spec.Max + 1, Integer.MaxValue}
                Dim reloaded As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWith(spec.Name, raw))
                Dim expected As Integer = Math.Max(spec.Min, Math.Min(spec.Max, raw))
                Assert.Equal(expected, CInt(prop.GetValue(reloaded)))
            Next
        Next
    End Sub

    <Fact>
    Public Sub The_numeric_inventory_covers_every_integer_property_including_the_two_specials()
        Dim listed As New HashSet(Of String)(NumericSpecs().Select(Function(spec) spec.Name)) From {"InterfaceScalePercent", "InterfaceScaleRelativePercent", "PanelThumbnailSize", "EpubColumnWidth", "HtmlColumnWidth", "TextEncodingFallbackCodePage"}
        Dim actual As New HashSet(Of String)(ModernViewerPreferences.WritableProperties().
                                             Where(Function(prop) prop.PropertyType = GetType(Integer)).
                                             Select(Function(prop) prop.Name))
        Assert.Empty(actual.Except(listed))   ' a new Integer property must join an inventory test
        Assert.Empty(listed.Except(actual))   ' a removed one must leave it
    End Sub

    <Fact>
    Public Sub The_choice_inventory_covers_every_string_property_that_is_not_free_form()
        Dim choiceNames As New HashSet(Of String)(ChoiceSpecs().Select(Function(spec) spec.Name))
        Dim freeNames As New HashSet(Of String) From {
            "IncludedExtensions", "DocumentExtensions", "OtherExtensions", "PreferredAudioLanguage", "PreferredSubtitleLanguage",
            "CustomHotkeysJson", "GesturesMapJson", "FolderZoomHistory", "VideoPositionHistory", "DocumentPageHistory", "FileManagerPlaceSorts",
            "DocumentBookmarks", "DocumentAppearanceHistory", "DocumentTtsVoice", "EpubFontFamily", "HtmlFontFamily",
            "TextFontFamilyProportional", "TextFontFamilyMonospace", "DocumentConverterLocation", "DocumentOcrLanguages", "DocumentSourceLanguage", "DocumentTargetLanguage", "DocumentLocalModel",
            "ChromeRow1Place", "ChromeRow2Place", "ChromeStatusPlace", "ChromeWindowControlsPlace", "ChromeTransportPlace",
            "RecipientsOverlayPlace", "VideoFramesFolder"}   ' L0281 T-6: the recipients table's place on the shared model (a free-form corner:dx,dy text like the panels')
        Dim actual As New HashSet(Of String)(ModernViewerPreferences.WritableProperties().
                                             Where(Function(prop) prop.PropertyType = GetType(String)).
                                             Select(Function(prop) prop.Name))
        Assert.Empty(actual.Except(choiceNames).Except(freeNames))
        Assert.Empty(choiceNames.Except(actual))
        Assert.Empty(freeNames.Except(actual))
    End Sub

    <Fact>
    Public Sub Free_string_properties_survive_null_and_garbage()
        Dim p As New ModernViewerPreferences() With {
            .IncludedExtensions = Nothing, .PreferredAudioLanguage = Nothing,
            .PreferredSubtitleLanguage = Nothing, .CustomHotkeysJson = "not json",
            .GesturesMapJson = "not json",
            .FolderZoomHistory = "not json", .VideoPositionHistory = Nothing,
            .DocumentPageHistory = Nothing}
        p.Normalize()
        Assert.Equal("[]", p.IncludedExtensions)
        Assert.Equal(String.Empty, p.PreferredAudioLanguage)
        Assert.Equal(String.Empty, p.PreferredSubtitleLanguage)
        Assert.Equal("{}", p.CustomHotkeysJson)
        Assert.Equal(String.Empty, p.GesturesMapJson)
        Assert.Equal("[]", p.FolderZoomHistory)
        Assert.Equal("[]", p.VideoPositionHistory)
        Assert.Equal("[]", p.DocumentPageHistory)
    End Sub

    <Fact>
    Public Sub GesturesMapJson_normalizes_null_garbage_non_object_and_keeps_valid_object()
        For Each invalid As String In {Nothing, "", "   ", "not json", "[1,2]"}
            Dim p As New ModernViewerPreferences() With {.GesturesMapJson = invalid}
            p.Normalize()
            Assert.Equal(String.Empty, p.GesturesMapJson)
        Next
        Dim valid As New ModernViewerPreferences() With {.GesturesMapJson = " { ""LU"" : ""NextFile"" } "}
        valid.Normalize()
        Assert.Equal("{ ""LU"" : ""NextFile"" }".Trim(), valid.GesturesMapJson)

        Dim clampedHigh As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWith("GesturesThreshold", 999))
        Assert.Equal(60, clampedHigh.GesturesThreshold)
        Dim clampedLow As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWith("GesturesThreshold", 1))
        Assert.Equal(15, clampedLow.GesturesThreshold)
        Dim casedTrigger As ModernViewerPreferences = ModernViewerPreferences.FromJson(JsonWithString("GesturesTriggerButton", "left"))
        Assert.Equal("Left", casedTrigger.GesturesTriggerButton)
    End Sub

    <Fact>
    Public Sub The_boolean_inventory_covers_every_persisted_boolean_property()
        ' A Boolean can only be true or false, so there is nothing to fold - the list
        ' exists so a NEW property cannot slip past the inventory unnoticed.
        Dim listed As New HashSet(Of String) From {
            "AdvanceAfterCopy", "AllowNewWindows", "AnimatedViaVideo", "AnimatedViaVideoFfmpegAsked", "AudioControlsAlwaysVisible", "AudioVisualiser", "AutoAcceptLiveCast", "ConfirmLargeRemoteDownload",
            "RevealStatusOnFileOperation",
            "FileManagerShowHiddenFiles", "FileManagerShowLocalPlaces", "FileManagerShowResourcePlaces", "FileManagerShowDevicePlaces", "FileManagerRememberSort", "FilesTwoPanes", "FilesShowTree",
            "CreateMissingDestination", "DeleteToRecycleBin", "IncludeAudioInNavigation",
            "IncludeDocumentInNavigation", "IncludeSubfolders", "IncludeVideoInNavigation", "ModernChrome", "ChromePinned", "ChromeRow1Pinned", "ChromeRow2Pinned", "ChromeStatusPinned", "RecipientsOverlayPinned", "ChromeWindowControlsPinned", "ChromeDocumentPinned", "ChromeTransportPinned",
            "ReduceMotion", "RememberVideoPosition", "ResumeLastPlayback", "BackgroundPreload", "SortOtherFiles", "SecureIncludeInNavigation",
            "SecureShowTrueName", "ShowVideoControlsWhenPaused", "StopSlideshowOnManualNavigation",
            "VideoAutoplay", "PreloadVideoDriver", "RecipientsOverlayHasCustomPosition", "FullPdfReader", "FullEpubReader", "RememberDocumentPosition", "RememberDocumentAppearance",
            "DocumentBoundaryNavigation", "DocumentTtsEnabled", "PdfFirstPageAlone", "PdfThumbnailPanel", "PdfOutlinePanel", "PdfSearchCase", "EpubUseBookStyles", "EpubUseEmbeddedFonts",
            "HtmlViewerEnabled", "HtmlOnlinePagesEnabled", "HtmlWrapWideContent", "HtmlRememberPosition", "HtmlRememberAppearance", "HtmlFindCase", "HtmlFindWholeWord",
            "FullTextReaderEnabled", "TextEditingEnabled", "TextTranslationEnabled", "TextWrap", "TextLineNumbers", "TextWhitespace", "TextStatusBar",
            "TextRememberEncoding", "TextRememberPosition", "TextSearchCase", "TextSearchWholeWord", "TextRegexSearch", "TextSyntaxHighlighting",
            "TextRecoveryAutosave", "TextBackupOnSave", "DocumentConverterEnabled", "DocumentOpenResultAutomatically", "DocumentReuseResults", "DocumentKeepCompletedResults",
            "GesturesEnabled", "GesturesShowHud", "GesturesShowTrail",
            "ExplorerMenuEnabled", "ExplorerMenuOpenImages", "ExplorerMenuOpenVideoAudio", "ExplorerMenuOpenDocuments", "ExplorerMenuOpenArchives",
            "ExplorerMenuOpenFolder", "ExplorerMenuConvertDocument", "ExplorerMenuScheduleBackup", "ExplorerMenuScheduleOperation", "ExplorerMenuShareFolder", "ExplorerMenuBroadcast"}
        Dim actual As New HashSet(Of String)(ModernViewerPreferences.WritableProperties().
                                             Where(Function(prop) prop.PropertyType = GetType(Boolean)).
                                             Select(Function(prop) prop.Name))
        Assert.Empty(actual.Except(listed))
        Assert.Empty(listed.Except(actual))
    End Sub

    <Fact>
    Public Sub Export_then_import_round_trips_every_property()
        Dim p As New ModernViewerPreferences() With {
            .NameCollisionPolicy = "rename", .AfterFileOperation = "closeIfEmpty",
            .AdvanceAfterCopy = False, .RevealStatusOnFileOperation = True, .DeleteToRecycleBin = False, .ConfirmDelete = "never",
            .AutoAcceptLiveCast = True,
            .CreateMissingDestination = False, .IncludeSubfolders = True,
            .IncludedExtensions = "[""jpg"", ""png""]", .SortOtherFiles = True,
            .DocumentExtensions = "[""txt"", ""pdf""]", .OtherExtensions = "[""xyz""]",
            .TextPreviewMaxKb = 1024,
            .InterfaceScalePercent = 120,
            .InterfaceScaleRelativePercent = 110,
            .NewImageScaleMode = "perFolder", .ReduceMotion = True, .ModernChrome = False, .ChromePinned = True, .ChromeRow1Pinned = True, .ChromeRow2Pinned = True, .ChromeStatusPinned = True, .ChromeWindowControlsPinned = False, .ChromeDocumentPinned = True, .ChromeTransportPinned = True, .RecipientsOverlayPinned = True, .ChromeSize = "adaptive", .ChromeScalePercent = 175, .ChromeOpacityPercent = 75, .ChromeCornerRadius = 10,
            .ChromeRow1Place = "BR:24,36", .ChromeRow2Place = "TL:0,0", .ChromeStatusPlace = "TR:7,300",
            .ChromeWindowControlsPlace = "BL:24,36", .ChromeTransportPlace = "BR:1,2",
            .RecipientsOverlayPosition = "bottomRight", .RecipientsOverlayWidth = 400,
            .RecipientsOverlayFontSize = 14, .RecipientsOverlayOpacity = 77,
            .RecipientsOverlayVisibleRows = 8, .SlideshowRandomOrder = "shuffleCycle",
            .RecipientsOverlayHasCustomPosition = True, .RecipientsOverlayCustomX = -137, .RecipientsOverlayCustomY = 245,
            .RecipientsOverlayPlace = "BR:5,9",
            .StopSlideshowOnManualNavigation = True, .SlideshowUiMode = "toolbarAndStatus",
            .VideoAutoplay = False, .PreloadVideoDriver = False, .IncludeVideoInNavigation = False, .RememberVideoPosition = False,
            .VideoControlsHideDelaySec = 9, .ShowVideoControlsWhenPaused = False,
            .SeekShortSec = 5, .SeekMediumSec = 15, .SeekLongSec = 120, .HideCursorAfterSec = 9,
            .VideoSingleClickAction = "nextFile", .VideoEndAction = "repeat",
            .PreferredAudioLanguage = "ru", .PreferredSubtitleLanguage = "en",
            .AudioEndAction = "repeat", .IncludeAudioInNavigation = False,
            .IncludeDocumentInNavigation = True, .AudioControlsAlwaysVisible = False,
            .AudioVisualiser = False, .SleepTimerMinutes = 45, .StartupOpenMode = "lastFile",
            .VideoFramesFolder = "C:\Frames",
            .ResumeLastPlayback = True, .BackgroundPreload = False, .BackgroundPreloadBufferSize = 10, .AllowNewWindows = True, .RecentFilesLimit = 120,
            .RecentFoldersLimit = 64, .OcrDiskCacheMaxMb = 333, .DecodeCacheMaxMb = 1000,
            .AnimatedViaVideo = False, .AnimatedViaVideoFfmpegAsked = True, .ConfirmLargeRemoteDownload = False,
            .PanelViewMode = "list", .PanelThumbnailSize = 128, .PanelThumbCacheMb = 512,
            .FileManagerViewMode = "list", .FileManagerContentMode = "all", .FileManagerNonMediaOpenAction = "openWith",
            .FileManagerShowHiddenFiles = True, .FileManagerShowLocalPlaces = False, .FileManagerShowResourcePlaces = False,
            .FileManagerShowDevicePlaces = False, .FileManagerRememberSort = False, .FilesTwoPanes = True,
            .FilesPaneModeA = "list", .FilesPaneModeB = "thumbs", .FilesShowTree = False,
            .FileManagerPlaceSorts = "{""local:C:\\"":{""Column"":""Size"",""Descending"":true}}",
            .ArchiveCacheMaxMb = 4096, .ArchiveMaxEntryMb = 256, .ArchiveMaxEntries = 5000,
            .RemoteCacheMaxMb = 3000, .SecureIncludeInNavigation = False,
            .SecureRememberMinutes = 60, .SecureShowTrueName = False,
            .CustomHotkeysJson = "{""a"":""b""}",
            .GesturesEnabled = False, .GesturesTriggerButton = "Left", .GesturesThreshold = 40,
            .GesturesShowHud = False, .GesturesShowTrail = False, .GesturesMapJson = "{""LU"":""NextFile""}",
            .FolderZoomHistory = "[{""Path"":""C:\\z"",""Factor"":1.5}]",
            .VideoPositionHistory = "[{""Path"":""C:\\a.mp4"",""LastWriteUtcTicks"":5,""Length"":6,""Position"":0.5}]",
            .DocumentPageHistory = "[{""Path"":""C:\\doc.pdf"",""LastWriteUtcTicks"":5,""Length"":6,""PageNumber"":2}]",
            .FullPdfReader = True, .FullEpubReader = True, .RememberDocumentPosition = False, .RememberDocumentAppearance = False,
            .DocumentBoundaryNavigation = True, .DocumentFullscreenChrome = "visible", .DocumentTtsEnabled = True,
            .DocumentTtsVoice = "Installed voice", .DocumentTtsRate = 1.5,
            .PdfLayout = "spread", .PdfFirstPageAlone = False, .PdfSpreadDirection = "rtl", .PdfZoom = "manual", .PdfZoomPercent = 175,
            .PdfColorMode = "sepia", .PdfThumbnailPanel = True, .PdfOutlinePanel = True, .PdfPanelWidth = 300,
            .PdfSearchScope = "page", .PdfSearchCase = True, .PdfRenderQuality = "high", .PdfRenderCacheMb = 96, .PdfPrefetchPages = 2,
            .EpubLayout = "paginated", .EpubTheme = "dark", .EpubFontFamily = "serif", .EpubFontSize = 20,
            .EpubLineHeight = 2, .EpubParagraphSpacing = 1, .EpubHorizontalMargin = 24, .EpubColumnWidth = 100,
            .EpubAlignment = "left", .EpubHyphenation = "off", .EpubUseBookStyles = False, .EpubUseEmbeddedFonts = False,
            .EpubTocDepth = 8, .EpubSearchScope = "chapter", .DocumentMemoryCacheMb = 128, .DocumentDiskCacheMb = 256,
            .HtmlViewerEnabled = True, .HtmlOnlinePagesEnabled = True, .HtmlPresentation = "reader", .HtmlTheme = "sepia",
            .HtmlFontFamily = "serif", .HtmlFontSize = 22, .HtmlLineHeight = 2, .HtmlColumnWidth = 100, .HtmlMargin = 24,
            .HtmlZoom = 150, .HtmlWrapWideContent = True, .HtmlRememberPosition = False, .HtmlRememberAppearance = False,
            .HtmlFindCase = True, .HtmlFindWholeWord = True, .HtmlExternalLinks = "block", .HtmlHistoryLimit = 1000,
            .HtmlSnapshotCacheMb = 64,
            .FullTextReaderEnabled = True, .TextEditingEnabled = True, .TextTranslationEnabled = True,
            .TextFontFamilyProportional = "Georgia", .TextFontFamilyMonospace = "Courier New", .TextFontSize = 14.5F,
            .TextTheme = "sepia", .TextWrap = False, .TextLineNumbers = True, .TextTabWidth = 8, .TextLineSpacing = 1.5F,
            .TextWhitespace = True, .TextStatusBar = False, .TextEncodingFallbackCodePage = 1251, .TextRememberEncoding = False,
            .TextRememberPosition = False, .TextSearchCase = True, .TextSearchWholeWord = True, .TextRegexSearch = True,
            .TextReadWindowMb = 8, .TextEditingMaxMb = 32, .TextSyntaxHighlighting = False, .TextMarkdownPresentation = "rendered",
            .TextRecoveryAutosave = False, .TextRecoveryIntervalSeconds = 60, .TextBackupOnSave = False, .TextBackupVersions = 3,
            .TextTranslationScope = "file",
            .DocumentConverterEnabled = True, .DocumentProcessingMode = "local", .DocumentConverterLocation = "C:\Tools\doc-html-translate.exe",
            .DocumentOpenResultAutomatically = False, .DocumentOcrMode = "force", .DocumentOcrLanguages = "rus+eng", .DocumentSourceLanguage = "en",
            .DocumentTargetLanguage = "uk", .DocumentLocalModel = "llama3.1:8b", .DocumentPaidCostLimit = 25, .DocumentJobTimeoutMinutes = 90, .DocumentResultCacheMb = 2048,
            .DocumentResultRetentionDays = 30, .DocumentReuseResults = False, .DocumentResultDestination = "viewer", .DocumentKeepCompletedResults = True,
            .DocumentConvertShowHereChoice = "accepted",
            .ExplorerMenuEnabled = True, .ExplorerMenuOpenImages = False, .ExplorerMenuOpenVideoAudio = False, .ExplorerMenuOpenDocuments = False, .ExplorerMenuOpenArchives = False,
            .ExplorerMenuOpenFolder = False, .ExplorerMenuConvertDocument = False, .ExplorerMenuScheduleBackup = False, .ExplorerMenuScheduleOperation = False, .ExplorerMenuShareFolder = False, .ExplorerMenuBroadcast = False}
        p.DocumentBookmarks = System.Text.Json.JsonSerializer.Serialize(New DocumentBookmark() {
            New DocumentBookmark With {.Identity = New DocumentIdentity With {.Path = "book.pdf", .Length = 1}, .Position = New DocumentReadingPosition With {.PageNumber = 4}, .Label = "chapter"}})
        p.DocumentAppearanceHistory = System.Text.Json.JsonSerializer.Serialize(New ModernViewerPreferences.DocumentAppearanceEntry() {
            New ModernViewerPreferences.DocumentAppearanceEntry With {.Identity = New DocumentIdentity With {.Path = "book.pdf", .Length = 1}, .Values = New Dictionary(Of String, String) From {{"PdfColorMode", "night"}}}})
        p.Normalize()
        Dim defaults As New ModernViewerPreferences()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            Assert.NotEqual(prop.GetValue(defaults), prop.GetValue(p)) ' the fixture must not silently fall back to a default
        Next
        Dim reloaded As ModernViewerPreferences = ModernViewerPreferences.FromJson(p.ExportJson(includePersonalData:=True))
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            Assert.True(Equals(prop.GetValue(p), prop.GetValue(reloaded)), prop.Name)
        Next
        ' And it is stable: re-exporting the reload changes nothing.
        Assert.Equal(p.ExportJson(includePersonalData:=True), reloaded.ExportJson(includePersonalData:=True))
    End Sub

End Class
#End If
