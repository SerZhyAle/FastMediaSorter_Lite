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

    ''' <summary>A file that was refused.</summary>
    Friend Sub New(failed As CommandResult)
        Me.Failed = failed
        Me.Summary = ""
        Me.DetailLines = Array.Empty(Of String)()
    End Sub

    Friend Sub New(replaceCount As Integer, mergeCount As Integer, skippedCount As Integer, summary As String,
                   detailLines As IReadOnlyList(Of String), replace As ModernViewerPreferences, merge As ModernViewerPreferences,
                   Optional replaceHost As SettingsHostState = Nothing, Optional mergeHost As SettingsHostState = Nothing,
                   Optional producer As String = "", Optional exportedAt As String = "")
        Me.ReplaceCount = replaceCount
        Me.MergeCount = mergeCount
        Me.SkippedCount = skippedCount
        Me.Summary = summary
        Me.DetailLines = detailLines
        Me.Replace = replace
        Me.Merge = merge
        Me.ReplaceHost = If(replaceHost, New SettingsHostState())
        Me.MergeHost = If(mergeHost, New SettingsHostState())
        Me.Producer = If(producer, String.Empty)
        Me.ExportedAt = If(exportedAt, String.Empty)
    End Sub

    ''' <summary>The danger answer when the file could not be read; Nothing otherwise.</summary>
    Friend ReadOnly Property Failed As CommandResult
    ''' <summary>Neither Replace nor Merge would change a setting: report <see cref="Summary"/>, do not ask.</summary>
    Friend ReadOnly Property NothingToChange As Boolean
        Get
            Return Failed Is Nothing AndAlso ReplaceCount = 0 AndAlso MergeCount = 0
        End Get
    End Property
    Friend ReadOnly Property ReplaceCount As Integer
    Friend ReadOnly Property MergeCount As Integer
    ''' <summary>How many keys of the file are not imported.</summary>
    Friend ReadOnly Property SkippedCount As Integer
    ''' <summary>What was found, in counts: the text of the question, or of the notice when there is nothing to ask.</summary>
    Friend ReadOnly Property Summary As String
    ''' <summary>The preview: a headed section for what Replace would change, what Merge would change and
    ''' which keys are not imported. An empty section is left out.</summary>
    Friend ReadOnly Property DetailLines As IReadOnlyList(Of String)
    ''' <summary>The model Replace would apply.</summary>
    Friend ReadOnly Property Replace As ModernViewerPreferences
    ''' <summary>The model Merge would apply.</summary>
    Friend ReadOnly Property Merge As ModernViewerPreferences
    Friend ReadOnly Property ReplaceHost As SettingsHostState
    Friend ReadOnly Property MergeHost As SettingsHostState
    Friend ReadOnly Property Producer As String
    Friend ReadOnly Property ExportedAt As String
End Class

''' <summary>The result of <see cref="SettingsTransfer.ApplyWithBackup"/>. Named <c>SettingsTransferOutcome</c>
''' because <c>TransferOutcome</c> is already the file-transfer result of <c>src/Resources/TransferPlan.vb</c>.</summary>
Friend NotInheritable Class SettingsTransferOutcome

    Friend Sub New(result As CommandResult, writeFailedPath As String)
        Me.Result = result
        Me.WriteFailedPath = writeFailedPath
    End Sub

    Friend ReadOnly Property Result As CommandResult
    ''' <summary>The backup path when the new settings could not be written to the registry and the change was
    ''' taken back; Nothing otherwise.</summary>
    Friend ReadOnly Property WriteFailedPath As String
End Class

''' <summary>
''' Export, import and restore-defaults of the settings profile, without a window. The bodies come from
''' <c>Table_Form.ExpandedSettings.vb</c> (export, defaults, <c>ImportSettings</c>,
''' <c>ApplyImportedPreferencesWithBackup</c>); the dialogs, the question and the window restart stay with the
''' caller.
''' </summary>
Friend NotInheritable Class SettingsTransfer

    ''' <summary>The most keys not imported the preview names one by one.</summary>
    Friend Const MaxSkippedLines As Integer = 50

    Private Sub New()
    End Sub

    ''' <summary>The JSON of the profile; <paramref name="includePersonal"/> writes the legacy local format with
    ''' folder history and video positions (API keys and passwords are never exported). Shareable exports write
    ''' the "sza-settings-backup" 1.0 envelope.</summary>
    Friend Shared Function ExportText(prefs As ModernViewerPreferences, includePersonal As Boolean,
                                      Optional hostState As SettingsHostState = Nothing) As String
        If includePersonal Then Return prefs.ExportJson(True)
        Return SettingsBackupEnvelope.Export(prefs, hostState)
    End Function

    Friend Shared Function WriteExport(path As String, text As String) As CommandResult
        Try
            Sza.AtomicFile.AtomicFile.WriteAllBytes(path, New System.Text.UTF8Encoding(False).GetBytes(text))
            Return CommandResult.Ok(Localization.T("Настройки экспортированы."))
        Catch ex As Exception
            AppFileLogger.LogException("Settings export", ex)
            Return CommandResult.Danger(Localization.TF("Не удалось экспортировать настройки: {0}", FailureText.Describe(ex)))
        End Try
    End Function

    ''' <summary>Reads and validates a file, then works out what Replace and Merge would change against
    ''' <paramref name="live"/>. Nothing is written.</summary>
    Friend Shared Function ReadImport(path As String, live As ModernViewerPreferences,
                                      Optional liveHost As SettingsHostState = Nothing) As SettingsTransferPlan
        Dim document As SettingsDocument
        Try
            document = SettingsDocument.Parse(SettingsDocument.ReadText(path))
        Catch ex As Exception
            AppFileLogger.LogException("Settings import", ex)
            Return New SettingsTransferPlan(
                CommandResult.Danger(Localization.TF("Не удалось импортировать настройки: {0}", RefusalReason(ex))))
        End Try

        Dim plan As SettingsImportPlan.Plan = SettingsImportPlan.Build(live, document, liveHost)
        Return New SettingsTransferPlan(plan.ReplaceChanges.Count, plan.MergeChanges.Count, plan.Skipped.Count,
                                        Summarize(plan), Preview(plan), plan.Replaced, plan.Merged,
                                        plan.ReplacedHost, plan.MergedHost, plan.Producer, plan.ExportedAt)
    End Function

    Private Shared Function RefusalReason(ex As Exception) As String
        Dim refused As SettingsDocumentException = TryCast(ex, SettingsDocumentException)
        If refused Is Nothing Then Return FailureText.Describe(ex)
        Select Case refused.Fault
            Case SettingsDocumentFault.TooLarge
                Dim ceilingBytes As Integer = If(refused.LimitBytes > 0, refused.LimitBytes, SettingsDocument.MaxBytes)
                Dim ceilingMb As Integer = Math.Max(1, ceilingBytes \ (1024 * 1024))
                Return Localization.TF("Файл больше {0} МБ.", ceilingMb)
            Case SettingsDocumentFault.RepeatedKey
                Return Localization.TF("В файле дважды встречается ключ «{0}».",
                                       Localization.LtrValue(SettingsImportPlan.Shown(refused.Key)))
            Case SettingsDocumentFault.NewerVersion
                Return Localization.T("Файл создан более новой версией программы.")
            Case SettingsDocumentFault.TooDeep
                Return Localization.TF("Файл имеет слишком глубокую вложенность (максимум {0}).", SettingsBackupEnvelope.MaxDepth)
            Case SettingsDocumentFault.InvalidType
                Return Localization.TF("Параметр «{0}» имеет неверный тип значения.",
                                       Localization.LtrValue(SettingsImportPlan.Shown(refused.Key)))
            Case Else
                Return FailureText.Describe(ex)
        End Select
    End Function

    Private Shared Function Summarize(plan As SettingsImportPlan.Plan) As String
        If plan.ReplaceChanges.Count = 0 AndAlso plan.MergeChanges.Count = 0 AndAlso
           plan.Skipped.Count = 0 AndAlso plan.Disclosures.Count = 0 Then
            Return Localization.T("Файл прочитан. Отличий от текущих настроек нет.")
        End If
        Dim lines As New List(Of String)()
        If Not String.IsNullOrEmpty(plan.Producer) Then
            lines.Add(Localization.TF("Источник файла: {0}.", Localization.LtrValue(SettingsImportPlan.Shown(plan.Producer))))
        End If
        If plan.ReplaceChanges.Count = 0 AndAlso plan.MergeChanges.Count = 0 Then
            lines.Add(Localization.T("Файл прочитан. Отличий от текущих настроек нет."))
        Else
            lines.Add(Localization.TF("Файл прочитан. Изменится параметров: {0}.", plan.ReplaceChanges.Count))
            lines.Add(Localization.TF("При объединении изменится параметров: {0}.", plan.MergeChanges.Count))
        End If
        If plan.Skipped.Count > 0 Then lines.Add(Localization.TF("Не будет импортировано ключей из файла: {0}.", plan.Skipped.Count))
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Shared Function Preview(plan As SettingsImportPlan.Plan) As IReadOnlyList(Of String)
        If plan.ReplaceChanges.Count = 0 AndAlso plan.MergeChanges.Count = 0 AndAlso
           plan.Skipped.Count = 0 AndAlso plan.Disclosures.Count = 0 Then
            Return Array.Empty(Of String)()
        End If
        Dim lines As New List(Of String)()
        If Not String.IsNullOrEmpty(plan.Producer) Then
            lines.Add(Localization.TF("Источник файла: {0}.", Localization.LtrValue(SettingsImportPlan.Shown(plan.Producer))))
            If Not String.IsNullOrEmpty(plan.ExportedAt) Then
                lines.Add(Localization.TF("Дата экспорта: {0}.", Localization.LtrValue(SettingsImportPlan.Shown(plan.ExportedAt))))
            End If
        End If
        AddSection(lines, Localization.T("Приведено к допустимым значениям:"), plan.Disclosures)
        AddSection(lines, Localization.T("При замене:"), plan.ReplaceChanges)
        AddSection(lines, Localization.T("При объединении:"), plan.MergeChanges)
        Dim skipped As List(Of String) = plan.Skipped.Take(MaxSkippedLines).Select(Function(key) SettingsImportPlan.Shown(key)).ToList()
        If plan.Skipped.Count > MaxSkippedLines Then skipped.Add(Localization.TF("..и ещё {0}", plan.Skipped.Count - MaxSkippedLines))
        AddSection(lines, Localization.T("Не будет импортировано:"), skipped)
        Return lines
    End Function

    Private Shared Sub AddSection(lines As List(Of String), heading As String, items As IReadOnlyList(Of String))
        If items.Count = 0 Then Return
        lines.Add(heading)
        lines.AddRange(items.Select(Function(item) "  " & item))
    End Sub

    ''' <summary>A new default profile that keeps the personal records of <paramref name="live"/>
    ''' (<see cref="ModernViewerPreferences.PersonalDataNames"/>).</summary>
    Friend Shared Function Defaults(live As ModernViewerPreferences) As ModernViewerPreferences
        If live Is Nothing Then Throw New ArgumentNullException(NameOf(live))
        Dim result As New ModernViewerPreferences()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            If ModernViewerPreferences.PersonalDataNames.Contains(prop.Name) Then
                prop.SetValue(result, prop.GetValue(live))
            End If
        Next
        Return result
    End Function

    ''' <summary>Takes the app-private backup of <paramref name="live"/> (no backup, no import), then gives
    ''' <paramref name="incoming"/> to <paramref name="apply"/> (the caller replaces the live object and persists;
    ''' True = persisted). When that fails or throws, the previous profile is applied again, so neither the
    ''' running program nor the registry is left with the change (SETTINGS-BACKUP 2.2 rule 4).
    ''' <paramref name="backup"/> replaces the backup writer in a test.</summary>
    Friend Shared Function ApplyWithBackup(live As ModernViewerPreferences, incoming As ModernViewerPreferences,
                                           apply As Func(Of ModernViewerPreferences, Boolean),
                                           Optional backup As Func(Of ModernViewerPreferences, String) = Nothing) As SettingsTransferOutcome
        Return ApplyWithBackup(live, incoming, apply, Nothing, Nothing, Nothing, backup)
    End Function

    Friend Shared Function ApplyWithBackup(live As ModernViewerPreferences, incoming As ModernViewerPreferences,
                                           apply As Func(Of ModernViewerPreferences, Boolean),
                                           liveHost As SettingsHostState, incomingHost As SettingsHostState,
                                           applyHost As Func(Of SettingsHostState, Boolean),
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

        Dim previous As ModernViewerPreferences = SettingsImportPlan.Clone(live)
        Dim previousHost As SettingsHostState = If(liveHost Is Nothing, Nothing, liveHost.Clone())
        Dim persisted As Boolean
        Try
            persisted = apply(incoming)
            If persisted AndAlso applyHost IsNot Nothing AndAlso incomingHost IsNot Nothing Then
                persisted = applyHost(incomingHost)
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Settings import apply", ex)
            persisted = False
        End Try
        If persisted Then
            If liveHost IsNot Nothing AndAlso incomingHost IsNot Nothing Then
                liveHost.UiLanguage = incomingHost.UiLanguage
                liveHost.UiTheme = incomingHost.UiTheme
                liveHost.SlideshowIntervalSec = incomingHost.SlideshowIntervalSec
            End If
            Return New SettingsTransferOutcome(
                CommandResult.Ok(Localization.TF("Настройки импортированы. Резервная копия: {0}", backupPath) & vbCrLf &
                                 Localization.T("Масштаб интерфейса и режим запуска применятся после перезапуска.")), Nothing)
        End If
        Return New SettingsTransferOutcome(RollBack(live, previous, apply, backupPath, liveHost, previousHost, applyHost), backupPath)
    End Function

    ''' <summary>Applies the previous profile again. The live object holds it afterwards whatever happens; when
    ''' it cannot be written either, the caller's ordinary save retry is left to finish the job.</summary>
    Private Shared Function RollBack(live As ModernViewerPreferences, previous As ModernViewerPreferences,
                                     apply As Func(Of ModernViewerPreferences, Boolean), backupPath As String,
                                     Optional liveHost As SettingsHostState = Nothing,
                                     Optional previousHost As SettingsHostState = Nothing,
                                     Optional applyHost As Func(Of SettingsHostState, Boolean) = Nothing) As CommandResult
        Dim written As Boolean
        Try
            written = apply(previous)
            If applyHost IsNot Nothing AndAlso previousHost IsNot Nothing Then
                If Not applyHost(previousHost) Then written = False
            End If
        Catch ex As Exception
            AppFileLogger.LogException("Settings import rollback", ex)
            live.CopyFrom(previous)
            If liveHost IsNot Nothing AndAlso previousHost IsNot Nothing Then
                liveHost.UiLanguage = previousHost.UiLanguage
                liveHost.UiTheme = previousHost.UiTheme
                liveHost.SlideshowIntervalSec = previousHost.SlideshowIntervalSec
            End If
            Return CommandResult.Danger(Localization.TF("Не удалось записать настройки и вернуть прежние значения. Восстановите их из резервной копии: {0}", backupPath))
        End Try
        live.CopyFrom(previous)
        If liveHost IsNot Nothing AndAlso previousHost IsNot Nothing Then
            liveHost.UiLanguage = previousHost.UiLanguage
            liveHost.UiTheme = previousHost.UiTheme
            liveHost.SlideshowIntervalSec = previousHost.SlideshowIntervalSec
        End If
        If written Then
            Return CommandResult.Warning(Localization.TF("Записать настройки не удалось - изменения отменены. Резервная копия: {0}", backupPath))
        End If
        Return CommandResult.Warning(Localization.TF("Записать настройки не удалось - изменения отменены, запись прежних значений будет повторена автоматически. Резервная копия: {0}", backupPath))
    End Function

End Class
#End If
