#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

''' <summary>
''' What reading a settings file found, worked out before anything is asked or written (the order of
''' <c>Table_Form.ExpandedSettings.vb</c> <c>ImportSettings</c>: read and validate, work out what Replace
''' and Merge would change, then ask). Named <c>SettingsTransferPlan</c> because <c>SettingsImportPlan</c>
''' is already the module of <c>src/SettingsImport.vb</c>.
''' </summary>
Friend NotInheritable Class SettingsTransferPlan

    Friend Sub New(failed As CommandResult, nothingToChange As Boolean, replaceCount As Integer, mergeCount As Integer,
                   replaceLines As IReadOnlyList(Of String), replace As ModernViewerPreferences, merge As ModernViewerPreferences)
        Me.Failed = failed
        Me.NothingToChange = nothingToChange
        Me.ReplaceCount = replaceCount
        Me.MergeCount = mergeCount
        Me.ReplaceLines = If(replaceLines, Array.Empty(Of String)())
        Me.Replace = replace
        Me.Merge = merge
    End Sub

    ''' <summary>The danger answer when the file could not be read; Nothing otherwise.</summary>
    Friend ReadOnly Property Failed As CommandResult
    ''' <summary>The file equals the live settings: report it, do not ask.</summary>
    Friend ReadOnly Property NothingToChange As Boolean
    Friend ReadOnly Property ReplaceCount As Integer
    Friend ReadOnly Property MergeCount As Integer
    ''' <summary>The first 12 lines of what Replace would change.</summary>
    Friend ReadOnly Property ReplaceLines As IReadOnlyList(Of String)
    ''' <summary>The document as it is (Replace takes everything it describes).</summary>
    Friend ReadOnly Property Replace As ModernViewerPreferences
    ''' <summary>The model Merge would apply.</summary>
    Friend ReadOnly Property Merge As ModernViewerPreferences
End Class

''' <summary>The result of <see cref="SettingsTransfer.ApplyWithBackup"/>. Named <c>SettingsTransferOutcome</c>
''' because <c>TransferOutcome</c> is already the file-transfer result of <c>src/Resources/TransferPlan.vb</c>.</summary>
Friend NotInheritable Class SettingsTransferOutcome

    Friend Sub New(result As CommandResult, writeFailedPath As String)
        Me.Result = result
        Me.WriteFailedPath = writeFailedPath
    End Sub

    Friend ReadOnly Property Result As CommandResult
    ''' <summary>The backup path when the settings were applied but could not be written to the registry;
    ''' Nothing otherwise.</summary>
    Friend ReadOnly Property WriteFailedPath As String
End Class

''' <summary>
''' Export, import and restore-defaults of the settings profile, without a window. The bodies are copied from
''' <c>Table_Form.ExpandedSettings.vb</c> (export, defaults, <c>ImportSettings</c>,
''' <c>ApplyImportedPreferencesWithBackup</c>) with every Russian key unchanged; the dialogs, the question and the
''' window restart stay with the caller.
''' </summary>
Friend NotInheritable Class SettingsTransfer

    Private Sub New()
    End Sub

    ''' <summary>The JSON of the profile; <paramref name="includePersonal"/> adds the folder history and the
    ''' video positions (API keys and passwords are never exported).</summary>
    Friend Shared Function ExportText(prefs As ModernViewerPreferences, includePersonal As Boolean) As String
        Return prefs.ExportJson(includePersonal)
    End Function

    Friend Shared Function WriteExport(path As String, text As String) As CommandResult
        Try
            File.WriteAllText(path, text)
            Return CommandResult.Ok(Localization.T("Настройки экспортированы."))
        Catch ex As Exception
            AppFileLogger.LogException("Settings export", ex)
            Return CommandResult.Danger(Localization.TF("Не удалось экспортировать настройки: {0}", FailureText.Describe(ex)))
        End Try
    End Function

    ''' <summary>Reads and validates a file, then works out what Replace and Merge would change against
    ''' <paramref name="live"/>. Nothing is written.</summary>
    Friend Shared Function ReadImport(path As String, live As ModernViewerPreferences) As SettingsTransferPlan
        Dim imported As ModernViewerPreferences
        Try
            imported = ModernViewerPreferences.FromJson(File.ReadAllText(path))
        Catch ex As Exception
            AppFileLogger.LogException("Settings import", ex)
            Return New SettingsTransferPlan(
                CommandResult.Danger(Localization.TF("Не удалось импортировать настройки: {0}", FailureText.Describe(ex))),
                False, 0, 0, Nothing, Nothing, Nothing)
        End Try

        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, imported)
        Return New SettingsTransferPlan(Nothing, plan.ReplaceChanges.Count = 0, plan.ReplaceChanges.Count, plan.MergeChanges.Count,
                                        plan.ReplaceChanges.Take(12).ToList(), imported, plan.Merged)
    End Function

    ''' <summary>A new default profile that keeps the three histories of <paramref name="live"/>.</summary>
    Friend Shared Function Defaults(live As ModernViewerPreferences) As ModernViewerPreferences
        Dim result As New ModernViewerPreferences()
        result.FolderZoomHistory = live.FolderZoomHistory
        result.VideoPositionHistory = live.VideoPositionHistory
        result.DocumentPageHistory = live.DocumentPageHistory
        Return result
    End Function

    ''' <summary>Takes the app-private backup of <paramref name="live"/> (no backup, no import), then calls
    ''' <paramref name="apply"/> (the caller replaces the live object and persists; True = persisted).
    ''' <paramref name="backup"/> replaces the backup writer in a test.</summary>
    Friend Shared Function ApplyWithBackup(live As ModernViewerPreferences, incoming As ModernViewerPreferences,
                                           apply As Func(Of Boolean),
                                           Optional backup As Func(Of ModernViewerPreferences, String) = Nothing) As SettingsTransferOutcome
        Dim backupPath As String
        Try
            If backup Is Nothing Then
                backupPath = SettingsImportBackupStore.Create(live, SettingsImportBackupStore.DefaultDirectory())
            Else
                backupPath = backup(live)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Settings import backup", ex)
            Return New SettingsTransferOutcome(
                CommandResult.Danger(Localization.TF("Не удалось создать резервную копию: {0}", FailureText.Describe(ex))), Nothing)
        End Try

        Dim persisted As Boolean = apply()
        If persisted Then
            Return New SettingsTransferOutcome(
                CommandResult.Ok(Localization.TF("Настройки импортированы. Резервная копия: {0}", backupPath) & vbCrLf &
                                 Localization.T("Масштаб интерфейса и режим запуска применятся после перезапуска.")), Nothing)
        End If
        Return New SettingsTransferOutcome(
            CommandResult.Warning(Localization.TF("Настройки применены, но записать их не удалось. Повторная попытка будет сделана автоматически. Резервная копия: {0}", backupPath)),
            backupPath)
    End Function

End Class
#End If
