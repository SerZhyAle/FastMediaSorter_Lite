Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A2) - the live notes of the editor.
'
' The read-only sentences of a fill (L0299), a backup (L0298, L0346) and a deletion (D3), composed from the draft and from
' what the machine says about a volume. The machine is reached through IVolumeProbe, so a fact replaces it with a fake and the
' editor reads the disk at most as often as before. Nothing here shows a window or reads a control.

''' <summary>What the live notes read from the machine; replaced by a fake in the facts.</summary>
Friend Interface IVolumeProbe
    Function FillVolume(path As String) As FillVolumeInfo        ' FillVolumeInfo.Read
    Function FileDoPresent() As Boolean                          ' FileDoLocator.Find() <> ""
    Function DeleteVerdict(location As ScheduledLocation) As String   ' ScheduledText.VerdictText over RunExecutor.DeleteVerdictFor
End Interface

''' <summary>The probe of the program: the volume of a folder, the FileDO command line tool and the delete verdict of the engine.</summary>
Friend NotInheritable Class DefaultVolumeProbe
    Implements IVolumeProbe

    Private ReadOnly engine As ScheduledEngine

    Friend Sub New(engine As ScheduledEngine)
        Me.engine = engine
    End Sub

    Public Function FillVolume(path As String) As FillVolumeInfo Implements IVolumeProbe.FillVolume
        Return FillVolumeInfo.Read(path)
    End Function

    Public Function FileDoPresent() As Boolean Implements IVolumeProbe.FileDoPresent
        Return FileDoLocator.Find().Length > 0
    End Function

    Public Function DeleteVerdict(location As ScheduledLocation) As String Implements IVolumeProbe.DeleteVerdict
        Return ScheduledText.VerdictText(engine.RunExecutor.DeleteVerdictFor(location, 0))
    End Function
End Class

Friend NotInheritable Class ScheduledEditorNotes

    Private ReadOnly probe As IVolumeProbe
    ''' <summary>Whether filedo.exe was found - asked once per notes object, not on every key typed into the source box.</summary>
    Private fileDoPresent As Boolean?

    Friend Sub New(probe As IVolumeProbe)
        Me.probe = probe
    End Sub

    ''' <summary>The volume lines of a fill (the first one, two or three lines of UpdateFillNote, :829): the place it works on,
    ''' what the run does to the free space and the system-volume reserve; or the refusal for a network or non-folder source.
    ''' Empty while the source is empty.</summary>
    Friend Function FillVolumeLines(draft As ScheduledOperationDraft) As IReadOnlyList(Of String)
        Dim lines As New List(Of String)()
        Dim location As ScheduledLocation = If(draft.Source, New ScheduledLocation())
        Dim path As String = If(location.Path, "")
        If location.Kind <> ScheduledLocationKind.Path OrElse LooksLikeNetworkPath(path) Then
            lines.Add(Localization.T("Заполнение свободного места работает только с локальным диском или папкой на нём."))
        ElseIf path.Length > 0 Then
            Dim info As FillVolumeInfo = probe.FillVolume(path)
            If info.IsNetwork Then
                lines.Add(Localization.T("Заполнение свободного места работает только с локальным диском или папкой на нём."))
            ElseIf info.Known Then
                lines.Add(Localization.TF("Диск {0}: объём {1}, свободно {2}.", Localization.LtrValue(VolumeName(info.Root)),
                                          ScheduledText.SizeText(info.TotalBytes), ScheduledText.SizeText(info.FreeBytes)))
                lines.Add(Localization.TF("Свободное место ({0}) будет заполнено временными файлами и затем очищено.",
                                          ScheduledText.SizeText(info.FreeBytes)))
                If info.IsSystemVolume Then
                    lines.Add(Localization.T("Это системный диск: FileDO оставит свободными не меньше 10 ГБ и не меньше 10 % его объёма."))
                End If
            End If
        End If
        Return lines
    End Function

    ''' <summary>The SSD wear caveat of a fill; always shown (owner decision Q299-3, no drive-type detection).</summary>
    Friend Shared Function SsdLine() As String
        Return Localization.T("Перезапись свободного места на SSD увеличивает износ диска и не гарантирует полное удаление данных.")
    End Function

    ''' <summary>UpdateFillNote, :829, without the FileDO sentence: the volume lines, then the SSD caveat as the LAST line.</summary>
    Friend Function FillLines(draft As ScheduledOperationDraft) As IReadOnlyList(Of String)
        Dim lines As New List(Of String)(FillVolumeLines(draft))
        lines.Add(SsdLine())
        Return lines
    End Function

    ''' <summary>UpdateBackupNote, :501, without the password sentence and without the FileDO sentence: what the set holds and
    ''' names, what is retired and the skip-links line. <paramref name="stem"/> is <see cref="ScheduledOperation.BackupStem"/>.</summary>
    Friend Function BackupLines(draft As ScheduledOperationDraft, stem As String) As IReadOnlyList(Of String)
        Dim dated As Boolean = draft.Retention = BackupRetentionMode.Dated
        Dim keep As Integer = If(dated, draft.KeepDays, draft.KeepCount)
        Dim extension As String = If(draft.Sealed, ".fd-sec", ".zip")
        Dim lines As New List(Of String)()
        If draft.BackupSource = BackupSourceKind.BackupSet Then
            lines.Add(Localization.T("Каждый запуск сохраняет весь набор FileDO в один архив. Файлы набора не изменяются, исключения задаются в самом наборе."))
            If dated Then
                lines.Add(Localization.TF("Копии старше {0} дн. удаляются после проверки новой копии.", keep))
                If draft.KeepMonthly Then lines.Add(Localization.T("Самая ранняя копия каждого календарного месяца сохраняется бессрочно."))
                lines.Add(Localization.TF("Имена копий: {0}.", Localization.LtrValue(stem & "-2611171300" & extension)))
            Else
                lines.Add(Localization.TF("Хранится копий: {0}. Когда набор заполнен, новая копия после проверки заменяет самую старую.", keep))
                lines.Add(Localization.TF("Имена копий: {0}.", Localization.LtrValue(stem & "_001" & extension)))
            End If
        ElseIf dated Then
            lines.Add(Localization.TF("Каждый запуск сохраняет папку целиком с датой в имени файла. Копии старше {0} дн. удаляются после проверки новой копии.", keep))
            If draft.KeepMonthly Then
                lines.Add(Localization.T("Самая ранняя копия каждого календарного месяца сохраняется бессрочно."))
            End If
            lines.Add(Localization.TF("Исходная папка не изменяется. Имена копий: {0}.",
                                      Localization.LtrValue(stem & "-2611171300" & extension)))
        Else
            lines.Add(Localization.TF("Каждый запуск сохраняет папку целиком как следующую копию с номером от 001 до {0}.", keep))
            lines.Add(Localization.TF("Когда набор заполнен, новая копия после проверки заменяет самую старую. Исходная папка не изменяется. Имена копий: {0}.",
                                      Localization.LtrValue(stem & "_001" & extension)))
        End If
        If draft.SkipLinks Then
            lines.Add(Localization.T("Символические ссылки и точки соединения пропускаются и записываются в журнал."))
        End If
        Return lines
    End Function

    ''' <summary>UpdateVerdict, :869: the read-only verdict of a deletion, or "" when nothing is going to be removed.</summary>
    Friend Function VerdictLine(draft As ScheduledOperationDraft) As String
        If Not ScheduledEditorShape.Removes(draft.Action, draft.DeleteOriginals) Then Return ""
        Dim location As ScheduledLocation = If(draft.Source, New ScheduledLocation())
        Dim canonical As String = If(location.Kind = ScheduledLocationKind.Resource, location.ResourceId,
                                     If(location.Kind = ScheduledLocationKind.Drive, "drive", ScheduledPaths.CanonicalFolder(location.Path)))
        If canonical.Length = 0 Then
            Return Localization.T("Удаление: куда пойдут файлы, станет известно, когда будет указан источник.")
        End If
        Return Localization.TF("Удаление: {0}", probe.DeleteVerdict(location))
    End Function

    ''' <summary>True while filedo.exe is not found; the probe is asked once.</summary>
    Friend Function FileDoMissing() As Boolean
        If Not fileDoPresent.HasValue Then fileDoPresent = probe.FileDoPresent()
        Return Not fileDoPresent.Value
    End Function

    ''' <summary>"C" for "C:\" - the label has its own colon ("Диск C: .."); a mount-point folder keeps its path without the trailing separator.</summary>
    Friend Shared Function VolumeName(root As String) As String
        If String.IsNullOrEmpty(root) Then Return ""
        If root.Length >= 2 AndAlso root(1) = ":"c Then Return root.Substring(0, 1).ToUpperInvariant()
        Return root.TrimEnd("\"c)
    End Function

    ''' <summary>A UNC path (not the extended-length local form) is a network share: it is refused without touching the share, so a
    ''' path typed one letter at a time never waits on an unreachable server.</summary>
    Friend Shared Function LooksLikeNetworkPath(path As String) As Boolean
        If path Is Nothing Then Return False
        Return path.StartsWith("\\", StringComparison.Ordinal) AndAlso
               Not path.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not path.StartsWith("\\.\", StringComparison.Ordinal)
    End Function

End Class
