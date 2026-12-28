#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports Xunit

''' <summary>
''' Export, import and restore-defaults of the settings profile without a window (FMSWIN-0393 specs/20 slice
''' 20-A1): an unchanged file is "nothing to change", an unreadable or refused one is a danger answer, the
''' preview lists Replace, Merge and the keys not imported, the defaults keep all personal records, and a failed
''' registry write takes the change back and names the backup.
''' </summary>
<Collection("AppFileLogger")>
Public Class SettingsTransferTests

    Private Shared Function TempFile() As String
        Return Path.Combine(Path.GetTempPath(), "fms-settings-transfer-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")
    End Function

    <Fact>
    Public Sub ReadImport_of_a_file_equal_to_the_live_settings_has_nothing_to_change()
        Dim live As New ModernViewerPreferences()
        Dim path As String = TempFile()
        Try
            Dim written As CommandResult = SettingsTransfer.WriteExport(path, SettingsTransfer.ExportText(live, True))
            Assert.Equal("ok", written.Tone)
            Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(path, live)
            Assert.Null(plan.Failed)
            Assert.True(plan.NothingToChange)
            Assert.Equal(0, plan.ReplaceCount)
            Assert.Equal(0, plan.SkippedCount)
            Assert.Empty(plan.DetailLines)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    Private Shared Function Read(json As String, live As ModernViewerPreferences) As SettingsTransferPlan
        Dim path As String = TempFile()
        Try
            File.WriteAllText(path, json)
            Return SettingsTransfer.ReadImport(path, live)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Function

    <Fact>
    Public Sub The_preview_lists_what_replace_changes_what_merge_changes_and_what_is_not_imported()
        Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 33}
        Dim plan As SettingsTransferPlan = Read("{""SchemaVersion"":1,""Preferences"":{""RecentFoldersLimit"":11,""FutureSetting"":1}}", live)
        Assert.Null(plan.Failed)
        Assert.False(plan.NothingToChange)
        Assert.Equal(2, plan.ReplaceCount)
        Assert.Equal(1, plan.MergeCount)
        Assert.Equal(1, plan.SkippedCount)
        ' Three headed sections: two replace lines, one merge line, one key.
        Assert.Equal(7, plan.DetailLines.Count)
        Assert.Equal("  FutureSetting", plan.DetailLines(6))
        Assert.Equal(2, plan.DetailLines.Where(Function(line) line.StartsWith("  RecentFoldersLimit:", StringComparison.Ordinal)).Count())
        Assert.Equal(11, plan.Replace.RecentFoldersLimit)
        Assert.Equal(33, plan.Merge.RecentFilesLimit)
    End Sub

    <Fact>
    Public Sub A_file_with_only_unknown_keys_has_nothing_to_change_and_names_a_bounded_number_of_them()
        Dim keys As String = String.Join(",", Enumerable.Range(1, SettingsTransfer.MaxSkippedLines + 10).Select(
            Function(i) """K" & i.ToString(Globalization.CultureInfo.InvariantCulture) & """:1"))
        Dim plan As SettingsTransferPlan = Read("{""SchemaVersion"":1,""Preferences"":{" & keys & "}}", New ModernViewerPreferences())
        Assert.True(plan.NothingToChange)
        Assert.Equal(SettingsTransfer.MaxSkippedLines + 10, plan.SkippedCount)
        Assert.Equal(SettingsTransfer.MaxSkippedLines + 2, plan.DetailLines.Count) ' a heading, the keys, "and N more"
    End Sub

    <Theory>
    <InlineData("{""SchemaVersion"":1,""Preferences"":{""RecentFilesLimit"":9,""RecentFilesLimit"":10}}")>
    <InlineData("{""SchemaVersion"":2,""Preferences"":{}}")>
    <InlineData("{not json")>
    Public Sub A_refused_file_is_a_danger_answer_with_nothing_to_apply(json As String)
        Dim plan As SettingsTransferPlan = Read(json, New ModernViewerPreferences())
        Assert.NotNull(plan.Failed)
        Assert.Equal("danger", plan.Failed.Tone)
        Assert.False(plan.NothingToChange)
        Assert.Null(plan.Replace)
        Assert.Null(plan.Merge)
    End Sub

    <Fact>
    Public Sub ReadImport_of_an_unreadable_file_fails_with_the_danger_tone()
        Dim missing As String = Path.Combine(Path.GetTempPath(), "fms-no-such-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")
        Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(missing, New ModernViewerPreferences())
        Assert.NotNull(plan.Failed)
        Assert.Equal("danger", plan.Failed.Tone)
        Assert.False(plan.NothingToChange)
        Assert.Null(plan.Replace)
    End Sub

    <Fact>
    Public Sub WriteExport_replaces_a_file_with_utf8_bytes_without_a_mark_and_leaves_no_temporary()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-export-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim target As String = Path.Combine(folder, "x.json")
            File.WriteAllText(target, "old")
            Dim text As String = "{""name"":""" & ChrW(&HE9) & ChrW(&H424) & """}" & vbCrLf & "}" & vbLf
            Assert.Equal("ok", SettingsTransfer.WriteExport(target, text).Tone)
            Dim written As String = Assert.Single(Directory.GetFiles(folder))
            Assert.Equal(New System.Text.UTF8Encoding(False).GetBytes(text), File.ReadAllBytes(written))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteExport_to_an_unwritable_path_is_a_danger_answer()
        Dim result As CommandResult = SettingsTransfer.WriteExport(Path.Combine(Path.GetTempPath(), "fms-no-dir-" & Guid.NewGuid().ToString("N"), "x.json"), "{}")
        Assert.Equal("danger", result.Tone)
    End Sub

    <Fact>
    Public Sub Defaults_keep_every_personal_record_and_reset_other_settings()
        Dim live As New ModernViewerPreferences() With {
            .FolderZoomHistory = "[1]",
            .VideoPositionHistory = "[2]",
            .DocumentPageHistory = "[3]",
            .DocumentBookmarks = "[4]",
            .DocumentAppearanceHistory = "[5]",
            .DocumentConverterLocation = "C:\tools\doc-html-translate.exe",
            .VideoFramesFolder = "D:\Frames",
            .FileManagerPlaceSorts = "{""D:\\Photos"":""name""}",
            .InterfaceScaleRelativePercent = 150,
            .RecentFilesLimit = 99,
            .DocumentConverterEnabled = True}
        Dim result As ModernViewerPreferences = SettingsTransfer.Defaults(live)
        Dim fresh As New ModernViewerPreferences()
        Assert.Equal(8, ModernViewerPreferences.PersonalDataNames.Count)
        For Each name As String In ModernViewerPreferences.PersonalDataNames
            Dim prop As Reflection.PropertyInfo = GetType(ModernViewerPreferences).GetProperty(name)
            Assert.NotNull(prop)
            Assert.Equal(prop.GetValue(live), prop.GetValue(result))
        Next
        Assert.Equal("[1]", result.FolderZoomHistory)
        Assert.Equal("[2]", result.VideoPositionHistory)
        Assert.Equal("[3]", result.DocumentPageHistory)
        Assert.Equal("[4]", result.DocumentBookmarks)
        Assert.Equal("[5]", result.DocumentAppearanceHistory)
        Assert.Equal("C:\tools\doc-html-translate.exe", result.DocumentConverterLocation)
        Assert.Equal("D:\Frames", result.VideoFramesFolder)
        Assert.Equal("{""D:\\Photos"":""name""}", result.FileManagerPlaceSorts)
        Assert.Equal(fresh.InterfaceScaleRelativePercent, result.InterfaceScaleRelativePercent)
        Assert.Equal(fresh.RecentFilesLimit, result.RecentFilesLimit)
        Assert.Equal(fresh.DocumentConverterEnabled, result.DocumentConverterEnabled)
    End Sub

    <Fact>
    Public Sub Defaults_rejects_nothing()
        Assert.Throws(Of ArgumentNullException)(Function() SettingsTransfer.Defaults(Nothing))
    End Sub

    ' What each write attempt does: True/False is the answer of the host, Nothing throws.
    <Theory>
    <InlineData(False, True, "warning")>
    <InlineData(Nothing, True, "warning")>
    <InlineData(False, False, "warning")>
    <InlineData(False, Nothing, "danger")>
    <InlineData(Nothing, Nothing, "danger")>
    Public Sub A_failed_write_puts_the_previous_settings_back_and_names_the_backup(first As Boolean?, second As Boolean?, tone As String)
        Dim live As New ModernViewerPreferences() With {.RecentFilesLimit = 7}
        Dim attempts As New List(Of Integer)()
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            live, New ModernViewerPreferences() With {.RecentFilesLimit = 9},
            Function(incoming)
                live.CopyFrom(incoming) ' as the host does before it writes
                attempts.Add(incoming.RecentFilesLimit)
                Dim answer As Boolean? = If(attempts.Count = 1, first, second)
                If Not answer.HasValue Then Throw New IOException("registry refused")
                Return answer.Value
            End Function,
            Function(p) "C:\backup\b.fms-settings.json")
        Assert.Equal(New Integer() {9, 7}, attempts)
        Assert.Equal(7, live.RecentFilesLimit)
        Assert.Equal(tone, result.Result.Tone)
        Assert.Equal("C:\backup\b.fms-settings.json", result.WriteFailedPath)
        Assert.Contains("C:\backup\b.fms-settings.json", result.Result.Text)
    End Sub

    <Fact>
    Public Sub ApplyWithBackup_with_a_persisted_write_is_ok_and_names_no_failed_path()
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            New ModernViewerPreferences(), New ModernViewerPreferences(), Function(incoming) True, Function(p) "C:\backup\b.fms-settings.json")
        Assert.Null(result.WriteFailedPath)
        Assert.Equal("ok", result.Result.Tone)
        Assert.Contains("C:\backup\b.fms-settings.json", result.Result.Text)
    End Sub

    <Fact>
    Public Sub ApplyWithBackup_without_a_backup_applies_nothing()
        Dim applied As Boolean = False
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            New ModernViewerPreferences(), New ModernViewerPreferences(),
            Function(incoming)
                applied = True
                Return True
            End Function,
            Function(p) As String
                Throw New IOException("no private storage")
            End Function)
        Assert.False(applied)
        Assert.Equal("danger", result.Result.Tone)
        Assert.Null(result.WriteFailedPath)
    End Sub

End Class
#End If
