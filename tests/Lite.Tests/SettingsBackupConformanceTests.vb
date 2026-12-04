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
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports Xunit

''' <summary>
''' SETTINGS-BACKUP 0.2 conformance (sza-settings-backup 1.0 envelope, 41-key shared registry,
''' 12 vendored/programmatic vectors, section-4 allowlist exclusions, explicit legacy adapter,
''' host-state preview and rollback).
''' </summary>
<Collection("LocalizationState")>
Public Class SettingsBackupConformanceTests

    Private Shared ReadOnly VectorDir As String =
        Path.Combine(AppContext.BaseDirectory, "TestData", "settings-backup-vectors")

    Private Shared Function ReadVector(fileName As String) As String
        Return File.ReadAllText(Path.Combine(VectorDir, fileName), New UTF8Encoding(False, True))
    End Function

    Private Shared Function TempFile() As String
        Return Path.Combine(Path.GetTempPath(), "fms-backup-conf-" & Guid.NewGuid().ToString("N") & ".json")
    End Function

    Private Shared Function Sha256Hex(bytes As Byte()) As String
        Using sha As SHA256 = SHA256.Create()
            Return String.Concat(sha.ComputeHash(bytes).Select(Function(b) b.ToString("x2", CultureInfo.InvariantCulture)))
        End Using
    End Function

    <Fact>
    Public Sub Vendored_vectors_match_manifest_and_provenance()
        Dim manifestPath As String = Path.Combine(VectorDir, "manifest.json")
        Dim provenance As String = File.ReadAllText(Path.Combine(VectorDir, "PROVENANCE.txt"), Encoding.UTF8)

        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(manifestPath, Encoding.UTF8))
            Dim root As JsonElement = doc.RootElement
            Assert.Equal("SETTINGS-BACKUP", root.GetProperty("contract").GetString())
            Assert.Equal("0.2", root.GetProperty("contractVersion").GetString())
            Assert.Equal(SettingsBackupEnvelope.FormatId, root.GetProperty("format").GetString())
            Assert.Equal(SettingsBackupEnvelope.MaxBytes, root.GetProperty("maxBytes").GetInt32())
            Assert.Equal(SettingsBackupEnvelope.MaxDepth, root.GetProperty("maxDepth").GetInt32())
            Assert.Equal(41, root.GetProperty("sharedKeyCount").GetInt32())

            Dim cases As JsonElement = root.GetProperty("cases")
            Assert.Equal(12, cases.GetArrayLength())
            For Each entry As JsonElement In cases.EnumerateArray()
                If entry.GetProperty("programmatic").GetBoolean() Then
                    Assert.True(entry.GetProperty("minBytes").GetInt32() > SettingsBackupEnvelope.MaxBytes)
                    Continue For
                End If
                Dim fileName As String = entry.GetProperty("file").GetString()
                Dim fullPath As String = Path.Combine(VectorDir, fileName)
                Dim raw As Byte() = File.ReadAllBytes(fullPath)
                Assert.Equal(entry.GetProperty("bytes").GetInt32(), raw.Length)
                Dim digest As String = Sha256Hex(raw)
                Assert.Equal(entry.GetProperty("sha256").GetString(), digest)
                Assert.Contains(digest & "  " & fileName, provenance)
            Next
        End Using

        Dim manifestDigest As String = Sha256Hex(File.ReadAllBytes(manifestPath))
        Assert.Contains(manifestDigest & "  manifest.json", provenance)
    End Sub

    <Fact>
    Public Sub Shared_registry_declares_all_41_keys_and_13_excluded_categories()
        Assert.Equal(41, SettingsBackupEnvelope.SharedKeys.Length)
        Assert.Equal(41, SettingsBackupEnvelope.SharedKeys.Select(Function(k) k.Key).Distinct(StringComparer.Ordinal).Count())
        Assert.Equal(13, SettingsBackupEnvelope.CanonicalExcludedCategories.Length)
        Assert.Equal(13, SettingsBackupEnvelope.CanonicalExcludedCategories.Distinct(StringComparer.Ordinal).Count())
    End Sub

    <Fact>
    Public Sub Vector_01_valid_minimal_merges_and_retains_local_values()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("01-valid-minimal.json"))
        Assert.True(doc.IsSharedEnvelope)
        Assert.Equal("fms-web", doc.Producer)

        Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 42, .ReduceMotion = True}
        Dim liveHost As New SettingsHostState() With {.UiLanguage = "uk", .UiTheme = "dark", .SlideshowIntervalSec = 25}
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, doc, liveHost)

        Assert.Equal("en", plan.MergedHost.UiLanguage)
        Assert.Equal("dark", plan.MergedHost.UiTheme)
        Assert.Equal(25, plan.MergedHost.SlideshowIntervalSec)
        Assert.Equal(42, plan.Merged.RecentFilesLimit)
        Assert.True(plan.Merged.ReduceMotion)
    End Sub

    <Fact>
    Public Sub Vector_02_valid_full_shared_maps_supported_keys_and_skips_unsupported()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("02-valid-full-shared.json"))
        Assert.True(doc.IsSharedEnvelope)
        Assert.Equal("fms-a", doc.Producer)

        Dim live As New ModernViewerPreferences() With {.AudioVisualiser = False}
        Dim liveHost As New SettingsHostState() With {.UiLanguage = "en", .UiTheme = "system", .SlideshowIntervalSec = 10}
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, doc, liveHost)

        Assert.Equal("uk", plan.ReplacedHost.UiLanguage)
        Assert.Equal("dark", plan.ReplacedHost.UiTheme)
        Assert.Equal(15, plan.ReplacedHost.SlideshowIntervalSec)
        Assert.True(plan.Replaced.ReduceMotion)
        Assert.Equal("list", plan.Replaced.PanelViewMode)
        Assert.Equal("list", plan.Replaced.FileManagerViewMode)
        Assert.True(plan.Replaced.IncludeVideoInNavigation)
        Assert.True(plan.Replaced.IncludeAudioInNavigation)
        Assert.False(plan.Replaced.IncludeDocumentInNavigation)
        Assert.False(plan.Replaced.SortOtherFiles)
        Assert.True(plan.Replaced.FileManagerShowHiddenFiles)
        Assert.True(plan.Replaced.IncludeSubfolders)
        Assert.False(plan.Replaced.AdvanceAfterCopy)
        Assert.Equal("replace", plan.Replaced.NameCollisionPolicy)
        Assert.True(plan.Replaced.DeleteToRecycleBin)
        Assert.Equal("permanentOnly", plan.Replaced.ConfirmDelete)
        Assert.True(plan.Replaced.ResumeLastPlayback)
        Assert.Equal("uk", plan.Replaced.PreferredAudioLanguage)
        Assert.Equal("en", plan.Replaced.PreferredSubtitleLanguage)
        Assert.Equal("repeat", plan.Replaced.AudioEndAction)
        Assert.Equal(5, plan.Replaced.VideoControlsHideDelaySec)
        Assert.Equal(192, plan.Replaced.PanelThumbnailSize)
        Assert.Equal(512, plan.Replaced.PanelThumbCacheMb)
        Assert.Equal(256, plan.Replaced.DecodeCacheMaxMb)

        ' Unsupported registry token "equalizerBars" keeps local in Merge, resets to default in Replace, and is disclosed.
        Assert.False(plan.Merged.AudioVisualiser)
        Assert.True(plan.Replaced.AudioVisualiser)
        Assert.Contains("playback.audioBackdrop", doc.Skipped)
        Assert.Contains("sorting.copyConflict", doc.Skipped)
        Assert.Contains("vr.stereoMode", doc.Skipped)
    End Sub

    <Fact>
    Public Sub Vector_03_valid_with_extensions_skips_other_product_subtree_and_discloses_it()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("03-valid-with-extensions.json"))
        Assert.Equal("fms-web", doc.Producer)
        Assert.Contains("extensions.fms-web", doc.Skipped)
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(New ModernViewerPreferences(), doc, New SettingsHostState())
        Assert.Equal("en", plan.MergedHost.UiLanguage)
        Assert.Equal("light", plan.MergedHost.UiTheme)
        Assert.Equal("grid", plan.Merged.PanelViewMode)
    End Sub

    <Fact>
    Public Sub Vector_04_merge_explicit_defaults_overwrites_differing_local_values()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("04-merge-explicit-defaults.json"))
        Dim live As New ModernViewerPreferences() With {.AdvanceAfterCopy = False, .RecentFilesLimit = 77}
        Dim liveHost As New SettingsHostState() With {.UiLanguage = "de", .UiTheme = "dark", .SlideshowIntervalSec = 45}
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, doc, liveHost)

        Assert.Equal("system", plan.MergedHost.UiTheme)
        Assert.Equal(10, plan.MergedHost.SlideshowIntervalSec)
        Assert.True(plan.Merged.AdvanceAfterCopy)
        ' Unsupplied local values remain untouched under Merge.
        Assert.Equal("de", plan.MergedHost.UiLanguage)
        Assert.Equal(77, plan.Merged.RecentFilesLimit)
    End Sub

    <Fact>
    Public Sub Vector_05_forward_compat_minor_unknowns_accepts_and_discloses_skips()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("05-forward-compat-minor-unknowns.json"))
        Assert.Equal(1, doc.EnvelopeMinorVersion)
        Assert.Equal("fms-tv", doc.Producer)
        Assert.Contains("futureMeta", doc.Skipped)
        Assert.Contains("future.flag", doc.Skipped)
        Assert.Contains("playback.endAction", doc.Skipped)

        Dim live As New ModernViewerPreferences() With {.AudioEndAction = "repeat"}
        Dim liveHost As New SettingsHostState() With {.UiTheme = "light"}
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, doc, liveHost)

        Assert.Equal("dark", plan.MergedHost.UiTheme)
        Assert.Equal("repeat", plan.Merged.AudioEndAction)
        Assert.Equal("next", plan.Replaced.AudioEndAction)
    End Sub

    <Theory>
    <InlineData("06-reject-higher-major.json", "NewerVersion")>
    <InlineData("07-reject-duplicate-key.json", "RepeatedKey")>
    <InlineData("08-reject-invalid-type.json", "InvalidType")>
    <InlineData("09-reject-over-depth.json", "TooDeep")>
    Public Sub Rejection_vectors_refuse_document_with_typed_fault(fileName As String, expectedFaultName As String)
        Dim ex As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(
            Sub() SettingsDocument.Parse(ReadVector(fileName)))
        Assert.Equal(expectedFaultName, ex.Fault.ToString())
    End Sub

    <Fact>
    Public Sub Vector_10_hostile_nested_secrets_strips_hostile_fields_and_preserves_personal_state()
        Dim doc As SettingsDocument = SettingsDocument.Parse(ReadVector("10-hostile-nested-secrets.json"))
        For Each forbidden As String In {"password", "deviceKey", "privateKey", "pin", "token", "extensions.fms-web"}
            Assert.Contains(forbidden, doc.Skipped)
        Next

        Dim live As New ModernViewerPreferences() With {
            .VideoFramesFolder = "D:\Private\Frames",
            .AnimatedViaVideoFfmpegAsked = True
        }
        live.StoreFolderZoom("D:\Private\Album", 1.5R)
        Dim liveHost As New SettingsHostState() With {.UiLanguage = "en"}
        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, doc, liveHost)

        Assert.Equal("uk", plan.MergedHost.UiLanguage)
        Assert.Equal("uk", plan.ReplacedHost.UiLanguage)
        Assert.Equal("D:\Private\Frames", plan.Replaced.VideoFramesFolder)
        Assert.Equal(live.FolderZoomHistory, plan.Replaced.FolderZoomHistory)
        Assert.True(plan.Replaced.AnimatedViaVideoFfmpegAsked)
    End Sub

    <Fact>
    Public Sub Vector_11_malformed_json_is_rejected_cleanly()
        Dim vectorPath As String = System.IO.Path.Combine(VectorDir, "11-reject-malformed.txt")
        Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 88}
        Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(vectorPath, live, New SettingsHostState())
        Assert.NotNull(plan.Failed)
        Assert.Equal("danger", plan.Failed.Tone)
        Assert.Equal(88, live.RecentFilesLimit)
    End Sub

    <Fact>
    Public Sub Vector_12_oversized_input_over_1_MiB_is_rejected_without_mutation()
        Dim padding As String = New String("a"c, SettingsBackupEnvelope.MaxBytes + 128)
        Dim hugeJson As String = "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0},""producer"":""fms-web"",""settings"":{""ui.language"":""en""},""extra"":""" & padding & """}"
        Assert.True(Encoding.UTF8.GetByteCount(hugeJson) >= 1048577)

        Dim ex As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(
            Sub() SettingsDocument.Parse(hugeJson))
        Assert.Equal(SettingsDocumentFault.TooLarge, ex.Fault)
        Assert.Equal(SettingsBackupEnvelope.MaxBytes, ex.LimitBytes)

        Dim path As String = TempFile()
        Try
            File.WriteAllText(path, hugeJson, New UTF8Encoding(False))
            Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 37}
            Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(path, live, New SettingsHostState())
            Assert.NotNull(plan.Failed)
            Assert.Equal("danger", plan.Failed.Tone)
            Assert.Equal(37, live.RecentFilesLimit)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub Export_writes_utf8_without_bom_and_round_trips_shared_and_extension_settings()
        Dim prefs As New ModernViewerPreferences() With {
            .ReduceMotion = True,
            .PanelViewMode = "list",
            .FileManagerViewMode = "list",
            .IncludeVideoInNavigation = True,
            .IncludeAudioInNavigation = False,
            .IncludeDocumentInNavigation = True,
            .SortOtherFiles = True,
            .NameCollisionPolicy = "replace",
            .ConfirmDelete = "never",
            .AudioEndAction = "stay",
            .AudioVisualiser = False,
            .PanelThumbnailSize = 256,
            .PanelThumbCacheMb = 1024,
            .DecodeCacheMaxMb = 2048,
            .ArchiveMaxEntries = 5000,
            .VideoFramesFolder = "D:\Private\Frames",
            .DocumentConverterLocation = "C:\Secret\tool.exe",
            .AnimatedViaVideoFfmpegAsked = True
        }
        prefs.StoreFolderZoom("D:\Private\Zoom", 2.0R)
        Dim host As New SettingsHostState() With {
            .UiLanguage = "uk",
            .UiTheme = "dark",
            .SlideshowIntervalSec = 25
        }

        Dim json As String = SettingsTransfer.ExportText(prefs, False, host)
        Dim path As String = TempFile()
        Try
            Dim writeOutcome As CommandResult = SettingsTransfer.WriteExport(path, json)
            Assert.Equal("ok", writeOutcome.Tone)

            Dim raw As Byte() = File.ReadAllBytes(path)
            Assert.False(raw.Length >= 3 AndAlso raw(0) = &HEF AndAlso raw(1) = &HBB AndAlso raw(2) = &HBF)

            Using parsed As JsonDocument = JsonDocument.Parse(raw)
                Dim root As JsonElement = parsed.RootElement
                Assert.Equal("sza-settings-backup", root.GetProperty("format").GetString())
                Assert.Equal(1, root.GetProperty("version").GetProperty("major").GetInt32())
                Assert.Equal(0, root.GetProperty("version").GetProperty("minor").GetInt32())
                Assert.Equal("fms-lite", root.GetProperty("producer").GetString())
                Assert.Equal(13, root.GetProperty("excludedCategories").GetArrayLength())
                Assert.Equal("uk", root.GetProperty("settings").GetProperty("ui.language").GetString())
                Assert.Equal("dark", root.GetProperty("settings").GetProperty("ui.theme").GetString())
                Assert.Equal(25, root.GetProperty("settings").GetProperty("slideshow.intervalSec").GetInt32())
                Assert.Equal("xlarge", root.GetProperty("settings").GetProperty("storage.thumbnailSizeTier").GetString())
                Assert.Equal("overwrite", root.GetProperty("settings").GetProperty("sorting.moveConflict").GetString())
                Assert.Equal(5000, root.GetProperty("extensions").GetProperty("fms-lite").GetProperty("ArchiveMaxEntries").GetInt32())

                Dim ext As JsonElement = root.GetProperty("extensions").GetProperty("fms-lite")
                For Each excludedName As String In SettingsBackupEnvelope.Section4ExcludedPropertyNames
                    Dim ignored As JsonElement
                    Assert.False(ext.TryGetProperty(excludedName, ignored), "Excluded property leaked: " & excludedName)
                Next
            End Using

            Assert.DoesNotContain("Private", json)
            Assert.DoesNotContain("Secret", json)

            Dim target As New ModernViewerPreferences()
            Dim targetHost As New SettingsHostState()
            Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(path, target, targetHost)
            Assert.Null(plan.Failed)
            Assert.Equal("uk", plan.ReplaceHost.UiLanguage)
            Assert.Equal("dark", plan.ReplaceHost.UiTheme)
            Assert.Equal(25, plan.ReplaceHost.SlideshowIntervalSec)
            Assert.Equal(5000, plan.Replace.ArchiveMaxEntries)
            Assert.Equal("replace", plan.Replace.NameCollisionPolicy)
            Assert.Equal("stay", plan.Replace.AudioEndAction)
            Assert.False(plan.Replace.AudioVisualiser)
            Assert.Equal(256, plan.Replace.PanelThumbnailSize)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub Reader_accepts_utf8_with_bom_and_rejects_invalid_utf8_and_unlabelled_json()
        Dim path As String = TempFile()
        Try
            Dim utf8WithBom As Byte() = New UTF8Encoding(True).GetPreamble().
                Concat(Encoding.UTF8.GetBytes(ReadVector("01-valid-minimal.json"))).ToArray()
            File.WriteAllBytes(path, utf8WithBom)
            Dim doc As SettingsDocument = SettingsDocument.Parse(SettingsDocument.ReadText(path))
            Assert.True(doc.IsSharedEnvelope)

            File.WriteAllBytes(path, New Byte() {&H7B, &H22, &HC3, &H28, &H22, &H7D})
            Assert.ThrowsAny(Of DecoderFallbackException)(Sub() SettingsDocument.ReadText(path))

            ' Unlabelled JSON matching structure without format or SchemaVersion is refused.
            Assert.Throws(Of FormatException)(Sub() SettingsDocument.Parse("{""settings"":{""ui.language"":""en""}}"))
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub Depth_8_passes_and_depth_9_is_rejected_and_duplicate_keys_in_extensions_fail()
        Dim depth8 As String = "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0},""producer"":""fms-web"",""settings"":{},""extensions"":{""fms-web"":{""l4"":{""l5"":{""l6"":{""l7"":{""l8"":{""v"":""ok""}}}}}}}}"
        Assert.NotNull(SettingsDocument.Parse(depth8))

        Dim depth9 As String = "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0},""producer"":""fms-web"",""settings"":{},""extensions"":{""fms-web"":{""l4"":{""l5"":{""l6"":{""l7"":{""l8"":{""l9"":{""v"":""too-deep""}}}}}}}}}"
        Dim deepEx As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(Sub() SettingsDocument.Parse(depth9))
        Assert.Equal(SettingsDocumentFault.TooDeep, deepEx.Fault)

        Dim dupExt As String = "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0},""producer"":""fms-lite"",""settings"":{},""extensions"":{""fms-lite"":{""RecentFilesLimit"":10,""RecentFiles\u004cimit"":20}}}"
        Dim dupEx As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(Sub() SettingsDocument.Parse(dupExt))
        Assert.Equal(SettingsDocumentFault.RepeatedKey, dupEx.Fault)
    End Sub

    <Fact>
    Public Sub Out_of_range_numeric_values_clamp_and_disclose_and_section4_in_own_extensions_is_ignored()
        Dim json As String = "{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0},""producer"":""fms-a"",""exportedAt"":""2026-12-03T12:00:00Z"",""settings"":{""slideshow.intervalSec"":999,""playback.controlsAutoHideSec"":0,""storage.thumbnailCacheBudgetMb"":16000},""extensions"":{""fms-lite"":{""VideoFramesFolder"":""C:\\Evil"",""AnimatedViaVideoFfmpegAsked"":false,""RecentFilesLimit"":88}}}"
        Dim doc As SettingsDocument = SettingsDocument.Parse(json)

        Assert.Equal(120, doc.HostState.SlideshowIntervalSec)
        Assert.Equal(1, doc.Preferences.VideoControlsHideDelaySec)
        Assert.Equal(4096, doc.Preferences.PanelThumbCacheMb)
        Assert.Equal(3, doc.Disclosures.Count)
        Assert.Contains("extensions.fms-lite.VideoFramesFolder", doc.Skipped)
        Assert.Contains("extensions.fms-lite.AnimatedViaVideoFfmpegAsked", doc.Skipped)

        Dim live As New ModernViewerPreferences() With {.VideoFramesFolder = "D:\Keep", .AnimatedViaVideoFfmpegAsked = True}
        Dim path As String = TempFile()
        Try
            File.WriteAllText(path, json, New UTF8Encoding(False))
            Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(path, live, New SettingsHostState())
            Assert.Equal(88, plan.Merge.RecentFilesLimit)
            Assert.Equal("D:\Keep", plan.Merge.VideoFramesFolder)
            Assert.True(plan.Merge.AnimatedViaVideoFfmpegAsked)
            Assert.Contains(plan.DetailLines, Function(line) line.Contains("fms-a"))
            Assert.Contains(plan.DetailLines, Function(line) line.Contains("2026-12-03T12:00:00Z"))
            Assert.Contains(plan.DetailLines, Function(line) line.Contains("slideshow.intervalSec: 999 -> 120"))
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub Rollback_restores_both_preferences_and_host_state_when_write_fails()
        Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 12}
        Dim incoming As New ModernViewerPreferences() With {.RecentFilesLimit = 44}
        Dim liveHost As New SettingsHostState() With {.UiLanguage = "en", .UiTheme = "light", .SlideshowIntervalSec = 10}
        Dim incomingHost As New SettingsHostState() With {.UiLanguage = "uk", .UiTheme = "dark", .SlideshowIntervalSec = 25}

        Dim hostCalls As New List(Of String)()
        Dim outcome As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            live, incoming,
            Function(p)
                live.CopyFrom(p)
                Return True
            End Function,
            liveHost, incomingHost,
            Function(h)
                hostCalls.Add(h.UiLanguage & ":" & h.UiTheme & ":" & h.SlideshowIntervalSec.ToString(CultureInfo.InvariantCulture))
                If hostCalls.Count = 1 Then Return False
                liveHost.UiLanguage = h.UiLanguage
                liveHost.UiTheme = h.UiTheme
                liveHost.SlideshowIntervalSec = h.SlideshowIntervalSec
                Return True
            End Function,
            Function(p) "C:\backup\host-rollback.fms-settings.json")

        Assert.Equal("warning", outcome.Result.Tone)
        Assert.Equal("C:\backup\host-rollback.fms-settings.json", outcome.WriteFailedPath)
        Assert.Equal(12, live.RecentFilesLimit)
        Assert.Equal("en", liveHost.UiLanguage)
        Assert.Equal("light", liveHost.UiTheme)
        Assert.Equal(10, liveHost.SlideshowIntervalSec)
        Assert.Equal({"uk:dark:25", "en:light:10"}, hostCalls.ToArray())
    End Sub

End Class
#End If
