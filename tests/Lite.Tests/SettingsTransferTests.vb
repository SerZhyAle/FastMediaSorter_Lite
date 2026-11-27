#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports Xunit

''' <summary>
''' Export, import and restore-defaults of the settings profile without a window (FMSWIN-0393 specs/20 slice
''' 20-A1): an unchanged file is "nothing to change", an unreadable one is a danger answer, the defaults keep the
''' three histories, and a failed registry write names the backup.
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
            Assert.Empty(plan.ReplaceLines)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
    End Sub

    <Fact>
    Public Sub ReadImport_of_a_changed_file_counts_and_caps_the_lines()
        Dim live As New ModernViewerPreferences()
        Dim changed As New ModernViewerPreferences() With {.InterfaceScaleRelativePercent = 125}
        Dim path As String = TempFile()
        Try
            File.WriteAllText(path, changed.ExportJson(True))
            Dim plan As SettingsTransferPlan = SettingsTransfer.ReadImport(path, live)
            Assert.Null(plan.Failed)
            Assert.False(plan.NothingToChange)
            Assert.True(plan.ReplaceCount >= 1)
            Assert.True(plan.ReplaceLines.Count <= 12)
            Assert.NotNull(plan.Replace)
            Assert.NotNull(plan.Merge)
        Finally
            If File.Exists(path) Then File.Delete(path)
        End Try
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
    Public Sub WriteExport_to_an_unwritable_path_is_a_danger_answer()
        Dim result As CommandResult = SettingsTransfer.WriteExport(Path.Combine(Path.GetTempPath(), "fms-no-dir-" & Guid.NewGuid().ToString("N"), "x.json"), "{}")
        Assert.Equal("danger", result.Tone)
    End Sub

    <Fact>
    Public Sub Defaults_keep_the_three_histories()
        Dim live As New ModernViewerPreferences() With {
            .FolderZoomHistory = "[1]", .VideoPositionHistory = "[2]", .DocumentPageHistory = "[3]", .InterfaceScaleRelativePercent = 150}
        Dim result As ModernViewerPreferences = SettingsTransfer.Defaults(live)
        Assert.Equal("[1]", result.FolderZoomHistory)
        Assert.Equal("[2]", result.VideoPositionHistory)
        Assert.Equal("[3]", result.DocumentPageHistory)
        Assert.Equal(New ModernViewerPreferences().InterfaceScaleRelativePercent, result.InterfaceScaleRelativePercent)
    End Sub

    <Fact>
    Public Sub ApplyWithBackup_with_a_failed_write_returns_the_backup_path()
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            New ModernViewerPreferences(), New ModernViewerPreferences(), Function() False, Function(p) "C:\backup\b.fms-settings.json")
        Assert.Equal("C:\backup\b.fms-settings.json", result.WriteFailedPath)
        Assert.Equal("warning", result.Result.Tone)
    End Sub

    <Fact>
    Public Sub ApplyWithBackup_with_a_persisted_write_is_ok_and_names_no_failed_path()
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            New ModernViewerPreferences(), New ModernViewerPreferences(), Function() True, Function(p) "C:\backup\b.fms-settings.json")
        Assert.Null(result.WriteFailedPath)
        Assert.Equal("ok", result.Result.Tone)
        Assert.Contains("C:\backup\b.fms-settings.json", result.Result.Text)
    End Sub

    <Fact>
    Public Sub ApplyWithBackup_without_a_backup_applies_nothing()
        Dim applied As Boolean = False
        Dim result As SettingsTransferOutcome = SettingsTransfer.ApplyWithBackup(
            New ModernViewerPreferences(), New ModernViewerPreferences(),
            Function()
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
