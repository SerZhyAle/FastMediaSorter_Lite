Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

' The words of scheduled file operations (ticket 222, section 7.6).
'
' Everything a person reads about an operation is composed here, at display time, from codes and numbers
' the engine stored - which is what lets a history written in one language be read in another, and keeps
' every sentence in the Share Manager's own string tables (13 languages, same change, parity tests).
' Nothing here reads a file or the registry; it is pure over its arguments, so it is held by a test.
Friend Module ScheduledText

    ' --- the vocabulary --------------------------------------------------------------------------------

    Friend Function ActionName(action As ScheduledAction) As String
        Select Case action
            Case ScheduledAction.Move : Return Localization.T("Перенос")
            Case ScheduledAction.Delete : Return Localization.T("Удаление")
            Case ScheduledAction.Archive : Return Localization.T("Архивация")
            Case ScheduledAction.FillFreeSpace : Return Localization.T("Заполнение свободного места с удалением (FileDO)")
            Case ScheduledAction.Backup : Return Localization.T("Резервная копия папки (FileDO)")
            Case Else : Return Localization.T("Копирование")
        End Select
    End Function

    Friend Function ConflictName(mode As ScheduledConflict) As String
        Select Case mode
            Case ScheduledConflict.Overwrite : Return Localization.T("Перезаписать")
            Case ScheduledConflict.KeepBoth : Return Localization.T("Оставить обе копии")
            Case Else : Return Localization.T("Пропустить")
        End Select
    End Function

    Friend Function TimeFilterName(filter As ScheduledTimeFilter) As String
        Select Case filter
            Case ScheduledTimeFilter.SinceLastRun : Return Localization.T("Новые с прошлого запуска")
            Case ScheduledTimeFilter.LastHour : Return Localization.T("За последний час")
            Case ScheduledTimeFilter.LastDay : Return Localization.T("За последние сутки")
            Case Else : Return Localization.T("За всё время")
        End Select
    End Function

    Friend Function MissedPolicyName(policy As MissedRunPolicy) As String
        Return If(policy = MissedRunPolicy.Skip,
                  Localization.T("Пропустить"),
                  Localization.TF("Выполнить один раз при запуске программы {0}", Localization.HostName()))
    End Function

    ' --- the schedule ----------------------------------------------------------------------------------

    ''' <summary>"6 h", "1 h 30 min", "15 min" - an interval in the shortest honest words.</summary>
    Friend Function IntervalText(minutes As Integer) As String
        Dim total As Integer = ScheduleMath.NormalizeInterval(minutes)
        Dim hours As Integer = total \ 60
        Dim rest As Integer = total Mod 60
        If hours = 0 Then Return Localization.TF("{0} мин", rest)
        If rest = 0 Then Return Localization.TF("{0} ч", hours)
        Return Localization.TF("{0} ч {1} мин", hours, rest)
    End Function

    Friend Function TimeOfDay(anchorMinutes As Integer) As String
        Dim wrapped As Integer = ScheduleMath.NormalizeAnchor(anchorMinutes)
        Return (wrapped \ 60).ToString("00", CultureInfo.InvariantCulture) & ":" & (wrapped Mod 60).ToString("00", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>"daily at 03:00", "every 6 h from 03:00", "every 2 days at 03:00".</summary>
    Friend Function ScheduleText(op As ScheduledOperation) As String
        Dim interval As Integer = ScheduleMath.NormalizeInterval(op.IntervalMinutes)
        Dim at As String = TimeOfDay(op.AnchorMinutes)
        If interval = ScheduleMath.MinutesPerDay Then Return Localization.TF("ежедневно в {0}", at)
        If interval Mod ScheduleMath.MinutesPerDay = 0 Then
            Return Localization.TF("каждые {0} дн. в {1}", interval \ ScheduleMath.MinutesPerDay, at)
        End If
        Return Localization.TF("каждые {0} с {1}", IntervalText(interval), at)
    End Function

    ''' <summary>A clock time in zero-padded 24-hour HH:mm form (e.g. "05:00", "04:30").</summary>
    Friend Function ClockTimeText(value As DateTime) As String
        Return value.ToString("HH:mm", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Short culture date with zero-padded 24-hour HH:mm clock time (e.g. "22.12.2026 05:00").</summary>
    Friend Function ShortDateTimeText(value As DateTime) As String
        Return value.ToString("d", CultureInfo.CurrentCulture) & " " & ClockTimeText(value)
    End Function

    ''' <summary>Long culture date with zero-padded 24-hour HH:mm:ss clock time.</summary>
    Friend Function FullDateTimeText(value As DateTime) As String
        Return value.ToString("D", CultureInfo.CurrentCulture) & " " & value.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>A wall-clock time for a row: the date only when it is not today.</summary>
    Friend Function WhenText(value As DateTime?, today As DateTime) As String
        If Not value.HasValue Then Return "-"
        Dim v As DateTime = value.Value
        Return Localization.LtrValue(If(v.Date = today.Date,
                                        ClockTimeText(v),
                                        ShortDateTimeText(v)))
    End Function

    ''' <summary>The autostart setting's state with the warning that goes with it (D2): the schedule works only
    ''' while the Share Manager runs. Nothing here switches the setting; the editor and the page both say it.</summary>
    Friend Function AutostartLine(enabled As Boolean, paused As Boolean) As String
        Dim text As String = If(enabled,
            Localization.TF("Программа {0} запускается при входе в Windows. Расписание работает, пока она запущена.", Localization.HostName()),
            Localization.TF("Программа {0} не запускается при входе в Windows, поэтому расписание работает только пока она открыта. Включить автозапуск можно в настройках программы.", Localization.HostName()))
        If paused Then text &= " " & Localization.T("Расписание приостановлено.")
        Return text
    End Function

    ''' <summary>The Manager settings scheduled page's read-only reflection of the machine switch (L0352): the state line the
    ''' thin invocation page shows, never a second editor of the same preference.</summary>
    Friend Function FeatureStateText(enabled As Boolean) As String
        Return If(enabled, Localization.T("Расписание на этом компьютере включено."),
                  Localization.T("Расписание на этом компьютере выключено."))
    End Function

    ''' <summary>The action as the list's action column says it (14-A1, mockup review item 2): the two actions whose
    ''' long names do not fit a column are shortened, every other one is <see cref="ActionName"/>.</summary>
    Friend Function ShortActionName(action As ScheduledAction) As String
        Select Case action
            Case ScheduledAction.FillFreeSpace : Return Localization.T("Заполнение места")
            Case ScheduledAction.Backup : Return Localization.T("Резервная копия")
            Case Else : Return ActionName(action)
        End Select
    End Function

    ' --- failures and notes ----------------------------------------------------------------------------

    ''' <summary>Splits "code|argument".</summary>
    Friend Sub SplitDetail(detail As String, ByRef code As String, ByRef argument As String)
        Dim text As String = If(detail, "")
        Dim bar As Integer = text.IndexOf("|"c)
        If bar < 0 Then
            code = text
            argument = ""
        Else
            code = text.Substring(0, bar)
            argument = text.Substring(bar + 1)
        End If
    End Sub

    ''' <summary>A recorded failure or wall detail as a sentence, in the language of now.</summary>
    Friend Function DescribeDetail(detail As String) As String
        Dim code As String = ""
        Dim argument As String = ""
        SplitDetail(detail, code, argument)
        If code.Length = 0 Then Return ""
        ' The argument is a path or a name: it keeps its own order inside a right-to-left sentence (FMSWIN-0594).
        Dim shown As String = Localization.LtrValue(argument)
        Select Case code
            Case "locked" : Return Localization.TF("файл занят другой программой: {0}", shown)
            Case "locked-in-folder" : Return Localization.TF("файл в этой папке занят другой программой: {0}", shown)
            Case "container-busy" : Return Localization.TF("защищённый контейнер занят другой программой: {0}", shown)
            Case "partial-failure" : Return Localization.TF("операция завершилась частично с ошибками: {0}", shown)
            Case "denied" : Return Localization.TF("нет доступа: {0}", shown)
            Case "missing" : Return Localization.TF("файл не найден: {0}", shown)
            Case "changed" : Return Localization.TF("файл изменился, пока шла работа: {0}", shown)
            Case "name-unsupported" : Return Localization.TF("имя оканчивается точкой или пробелом: {0}", shown)
            Case "backup-incomplete", "backup-incomplete-not-sent"
                Dim count As String = ""
                Dim place As String = ""
                SplitDetail(argument, count, place)
                If code = "backup-incomplete" Then
                    Return Localization.TF("резервная копия записана, но неполна: пропущено элементов: {0} ({1})", count, Localization.LtrValue(place))
                End If
                Return Localization.TF("резервная копия неполна и не отправлена на сервер: пропущено элементов: {0} ({1})", count, Localization.LtrValue(place))
            Case "exists" : Return Localization.TF("имя уже занято: {0}", shown)
            Case "invalid" : Return Localization.TF("недопустимое имя или путь: {0}", shown)
            Case "mismatch" : Return Localization.TF("копия не совпала с оригиналом: {0}", shown)
            Case "memory" : Return Localization.TF("не хватило памяти: {0}", shown)
            Case "kept-both" : Return Localization.TF("скопирован, но исходный файл остался на месте: {0}", shown)
            Case "transport" : Return Localization.TF("связь с папкой прервалась: {0}", shown)
            Case "disk-full" : Return Localization.TF("на диске не хватило места: {0}", shown)
            Case "too-large" : Return Localization.TF("файл больше предела пакета Google Drive: {0}", shown)
            Case "archive-unverified" : Return Localization.T("архив не прошёл проверку, исходные файлы оставлены на месте")
            Case "source-unreachable" : Return Localization.TF("исходная папка недоступна: {0}", shown)
            Case "source-denied" : Return Localization.TF("нет доступа к исходной папке: {0}", shown)
            Case "destination-unreachable" : Return Localization.TF("папка назначения недоступна: {0}", shown)
            Case "destination-denied" : Return Localization.TF("нет доступа к папке назначения: {0}", shown)
            Case "source-no-credential", "destination-no-credential"
                Return Localization.TF("для ресурса не сохранён пароль: {0}", shown)
            Case "source-key-not-pinned", "destination-key-not-pinned"
                Return Localization.TF("ключ сервера не подтверждён: {0}", shown)
            Case "source-device-revoked", "destination-device-revoked"
                Return Localization.TF("устройство отозвано: {0}", shown)
            Case "source-exchange-certificate", "destination-exchange-certificate"
                Return Localization.TF("сертификат сервера обмена изменился: {0}", shown)
            Case "source-signed-out", "destination-signed-out"
                If argument.StartsWith(ScheduledLocation.DriveLabel, StringComparison.Ordinal) Then Return Localization.TF("выполнен выход из Google Drive: {0}", shown)
                Return Localization.TF("выполнен выход из учётной записи обмена: {0}", shown)
            Case "source-drive-full", "destination-drive-full"
                Return Localization.TF("на Google Drive не хватило места: {0}", shown)
            Case "source-drive-unavailable", "destination-drive-unavailable"
                Return Localization.TF("нет связи с Google Drive: {0}", shown)
            Case "source-pin-locked", "destination-pin-locked"
                Return Localization.TF("требуется PIN-код или он изменился: {0}", shown)
            Case "source-offline", "destination-offline"
                Return Localization.TF("устройство сейчас не в сети: {0}", shown)
            Case "resource-removed" : Return Localization.TF("ресурс удалён из списка ресурсов: {0}", shown)
            Case "invalid-definition" : Return Localization.TF("определение не читается этой версией программы {0}", Localization.HostName())
            Case "filedo-missing" : Return Localization.T("FileDO не найден: установите компонент FileDO")
            Case "filedo-start" : Return Localization.TF("не удалось запустить FileDO: {0}", shown)
            Case "fill-failed" : Return Localization.TF("FileDO не смог заполнить свободное место: {0}", shown)
            Case "fill-not-proven" : Return Localization.TF("FileDO не подтвердил результат заполнения: {0}", shown)
            Case "fill-leftovers" : Return Localization.TF("в рабочей папке остались файлы, удалите её вручную: {0}", shown)
            Case "fill-network-drive" : Return Localization.TF("сетевой диск нельзя заполнять: {0}", shown)
            Case "backup-no-password" : Return Localization.T("пароль резервной копии не сохранён на этом компьютере: введите его в операции")
            Case "backup-filedo-unsupported" : Return WithFileDoInfo(Localization.T("установленный FileDO не умеет нумеровать резервные копии: обновите компонент FileDO"), shown)
            Case "backup-filedo-dated-unsupported" : Return WithFileDoInfo(Localization.T("установленный FileDO не поддерживает хранение резервных копий по дням: обновите компонент FileDO"), shown)
            Case "backup-filedo-skip-links-unsupported" : Return WithFileDoInfo(Localization.T("установленный FileDO не поддерживает пропуск символических ссылок в резервных копиях: обновите компонент FileDO"), shown)
            Case "backup-filedo-excludes-unsupported" : Return WithFileDoInfo(Localization.T("установленный FileDO не поддерживает исключение папок и файлов в резервных копиях: обновите компонент FileDO"), shown)
            Case "backup-filedo-set-unsupported" : Return WithFileDoInfo(Localization.T("установленный FileDO не умеет работать с наборами резервного копирования: обновите компонент FileDO"), shown)
            Case "backup-set-unreachable" : Return Localization.TF("набор FileDO «{0}» удалён или его папки недоступны", shown)
            Case "backup-source-refused" : Return Localization.TF("FileDO не принимает эту папку для резервной копии, измените операцию: {0}", shown)
            Case "backup-destination-refused" : Return Localization.TF("FileDO не может сохранять копии в эту папку, измените операцию: {0}", shown)
            Case "backup-remote-listing" : Return Localization.TF("Не удалось прочитать полный список папки на сервере: {0}", shown)
            Case "backup-remote-locked" : Return Localization.TF("Другая резервная копия работает с этим набором на сервере, повторите попытку позже: {0}", shown)
            Case "backup-remote-changed" : Return Localization.TF("Набор копий на сервере изменился во время запуска, повторите попытку позже: {0}", shown)
            Case "backup-remote-verify" : Return Localization.TF("Копия не совпала с созданной после загрузки на сервер: {0}", shown)
            Case "backup-remote-time" : Return Localization.TF("Время новой копии на сервере не позже прежней, повторите попытку позже: {0}", shown)
            Case "backup-remote-place" : Return Localization.TF("В папке на сервере уже есть файл с этим именем, не входящий в набор копий: {0}", shown)
            Case "backup-remote-move" : Return Localization.TF("Новая копия создана, но не заняла своё место на сервере и сохранена как {0}.", shown)
            Case "backup-remote-transport" : Return Localization.TF("Не удалось переписать файлы через ресурс: {0}", shown)
            Case "backup-remote-link" : Return Localization.TF("В источнике есть ссылка, которую резервная копия не обрабатывает: {0}", shown)
            Case "backup-remote-name" : Return Localization.TF("В источнике есть имя файла, которое Windows не принимает: {0}", shown)
            Case "backup-source-changed" : Return Localization.TF("Источник изменился во время записи промежуточной копии: {0}", shown)
            Case "backup-stage" : Return Localization.TF("Не удалось подготовить промежуточную папку на этом компьютере: {0}", shown)
            Case "backup-failed" : Return Localization.TF("FileDO не смог сделать резервную копию: {0}", shown)
            Case "backup-not-proven" : Return Localization.TF("FileDO не подтвердил резервную копию: {0}", shown)
            Case "backup-container-credential"
                Return Localization.TF("Не удалось открыть защищённый контейнер: пароль может быть неверным, файл может не быть контейнером, либо его изменили ({0}).", shown)
            Case "backup-container-damaged"
                Return Localization.TF("Защищённый контейнер повреждён или неполон ({0}).", shown)
            Case "backup-container-unsupported"
                Return Localization.TF("Этот защищённый контейнер создан неподдерживаемой версией формата ({0}).", shown)
            Case Else
                If code.StartsWith("issue-", StringComparison.Ordinal) Then Return IssueSentence(code, argument)
                Return Localization.TF("не удалось обработать: {0}", shown)
        End Select
    End Function

    Private Function WithFileDoInfo(baseMessage As String, shown As String) As String
        If String.IsNullOrEmpty(shown) Then Return baseMessage
        Return baseMessage & " (" & shown & ")"
    End Function

    ''' <summary>"issue-DestinationInsideSource|D:\x" is a refusal; the code names the rule, the argument the place.</summary>
    Private Function IssueSentence(code As String, argument As String) As String
        Dim parsed As ScheduledIssueCode
        If [Enum].TryParse(code.Substring("issue-".Length), parsed) Then
            Return IssueText(New ScheduledIssue(parsed, argument))
        End If
        Return Localization.T("определение не прошло проверку")
    End Function

    ''' <summary>The one plain message of SCHEDULED-OPERATIONS rule 5: the list was made by a newer version.</summary>
    Friend Function StoreTooNewText() As String
        Return Localization.TF("Список операций по расписанию сохранён более новой версией программы, поэтому он не показывается и не выполняется. Обновите программу {0}.", Localization.HostName())
    End Function

    ''' <summary>Plain-words warning for unreadable operation JSON files skipped when loading the store.</summary>
    Friend Function UnreadableFilesText(files As IReadOnlyList(Of String)) As String
        If files Is Nothing OrElse files.Count = 0 Then Return ""
        If files.Count = 1 Then
            Return Localization.TF("Не удалось прочитать файл операции {0} - он пропущен, остальные операции работают. Исправьте или удалите повреждённый файл в папке списка.",
                                   Localization.LtrValue(files(0)))
        End If
        Dim shown As String = String.Join(", ", files.Take(3).Select(Function(n) Localization.LtrValue(n)))
        If files.Count > 3 Then
            shown = Localization.TF("{0} и ещё {1}", shown, files.Count - 3)
        End If
        Return Localization.TF("Не удалось прочитать файлы операций ({0}): {1} - они пропущены, остальные операции работают. Исправьте или удалите повреждённые файлы в папке списка.",
                               files.Count, shown)
    End Function

    Friend Function IssueText(issue As ScheduledIssue) As String
        Select Case issue.Code
            Case ScheduledIssueCode.SourceMissing : Return Localization.T("Укажите папку-источник.")
            Case ScheduledIssueCode.DestinationMissing : Return Localization.T("Укажите папку назначения.")
            Case ScheduledIssueCode.SourceNotAbsolute
                Return Localization.T("Источник должен быть полным путём: диск:\папка или \\сервер\ресурс\папка.")
            Case ScheduledIssueCode.DestinationNotAbsolute
                Return Localization.T("Назначение должно быть полным путём: диск:\папка или \\сервер\ресурс\папка.")
            Case ScheduledIssueCode.DestinationInsideSource
                Return Localization.T("Папка назначения совпадает с источником или лежит внутри него.")
            Case ScheduledIssueCode.SourceProtected
                Return Localization.TF("Системные и программные папки нельзя использовать как источник: {0}", issue.Detail)
            Case ScheduledIssueCode.DestinationProtected
                Return Localization.TF("Системные и программные папки нельзя использовать как место назначения: {0}", issue.Detail)
            Case ScheduledIssueCode.TypeMaskEmpty : Return Localization.T("Выберите хотя бы один тип файлов.")
            Case ScheduledIssueCode.AgeBoundsContradict
                Return Localization.T("Возраст «младше» должен быть больше возраста «старше».")
            Case ScheduledIssueCode.SizeBoundsContradict
                Return Localization.T("Размер «меньше» должен быть больше размера «больше».")
            Case ScheduledIssueCode.NegativeBound : Return Localization.T("Значения условий не могут быть отрицательными.")
            Case ScheduledIssueCode.ResourceReadOnly
                Return Localization.T("Ресурс только для чтения: перенос и удаление в нём недоступны.")
            Case ScheduledIssueCode.ResourcePinLocked : Return Localization.T("Корень ресурса защищён PIN-кодом.")
            Case ScheduledIssueCode.ResourceMissing : Return Localization.T("Ресурс не найден в списке ресурсов.")
            Case ScheduledIssueCode.SameResourceFolder
                Return Localization.T("Источник и назначение - одна и та же папка ресурса.")
            Case ScheduledIssueCode.ResourceFolderOutsideRoot
                Return Localization.TF("Папка должна лежать внутри корня ресурса: {0}", issue.Detail)
            Case ScheduledIssueCode.DefinitionUnreadable
                Dim fragment As String = Localization.TF("определение не читается этой версией программы {0}", Localization.HostName())
                Return If(fragment.Length > 0, Char.ToUpperInvariant(fragment(0)) & fragment.Substring(1) & ".", fragment)
            Case ScheduledIssueCode.ResourceUnsupported
                Return Localization.T("Этот вид ресурса (ссылка обмена) нельзя использовать в операциях по расписанию.")
            Case ScheduledIssueCode.DriveBothSides
                Return Localization.T("Google Drive нельзя выбрать одновременно как источник и как назначение.")
            Case ScheduledIssueCode.DriveDeleteUnsupported
                Return Localization.T("Удаление по расписанию через Google Drive не поддерживается.")
            Case ScheduledIssueCode.DriveAgeUnsupported
                Return Localization.T("Возраст файла нельзя задавать для источника через Google Drive: время файла здесь - время его получения.")
            Case ScheduledIssueCode.LocalStorageRequired
                Return Localization.T("Заполнение свободного места работает только с локальным диском или папкой на нём.")
            Case ScheduledIssueCode.BackupNeedsPaths
                Return Localization.T("Резервная копия принимает обычные папки, ресурсы SFTP и SMB; Google Drive не поддерживается.")
            Case ScheduledIssueCode.BackupPasswordMissing
                Return Localization.T("Введите пароль для защищённой резервной копии.")
            Case ScheduledIssueCode.ChangedElsewhere
                Return Localization.T("Операцию изменили или удалили в другой программе. Список обновлён - откройте её снова.")
            Case ScheduledIssueCode.StoreBusy
                Return Localization.T("Список операций занят другой программой. Попробуйте ещё раз.")
            Case ScheduledIssueCode.StoreTooNew
                Return StoreTooNewText()
            Case ScheduledIssueCode.BackupExcludeInvalid
                Return Localization.TF("Недопустимый шаблон исключения для резервной копии: {0}", issue.Detail)
            Case ScheduledIssueCode.BackupSetMissing
                Return Localization.T("Выберите набор FileDO.")
            Case Else : Return Localization.T("Определение не прошло проверку.")
        End Select
    End Function

    ' --- delete verdicts (D3) --------------------------------------------------------------------------

    ''' <summary>"to the Recycle Bin" or "permanently - a network drive has no Recycle Bin": what a deletion
    ''' in a place does, by the viewer's rule.</summary>
    Friend Function VerdictText(decision As DeleteDecision) As String
        If decision Is Nothing OrElse Not decision.IsPermanent Then Return Localization.T("в Корзину")
        Return Localization.TF("безвозвратно - {0}", ReasonText(decision.Reason))
    End Function

    Friend Function ReasonText(reason As PermanentReason) As String
        Select Case reason
            Case PermanentReason.NoBinOnNetwork : Return Localization.T("на сетевом диске Корзины нет")
            Case PermanentReason.NoBinOnRemovable : Return Localization.T("на съёмном носителе Корзины нет")
            Case PermanentReason.BinDisabledOnVolume : Return Localization.T("Корзина отключена для этого диска")
            Case PermanentReason.FileExceedsBinQuota : Return Localization.T("файл больше, чем вмещает Корзина")
            Case PermanentReason.VolumeUnknown : Return Localization.T("это расположение не поддерживает Корзину")
            Case Else : Return Localization.T("в настройках просмотрщика Корзина выключена")
        End Select
    End Function

    ''' <summary>The recorded verdict of a run ("recycle", "permanent:NoBinOnNetwork", "mixed") as words.</summary>
    Friend Function RecordedVerdictText(verdict As String) As String
        If String.IsNullOrEmpty(verdict) Then Return ""
        Dim freeAtStart, written As Long
        If FillCommandLine.TryReadVerdict(verdict, freeAtStart, written) Then
            Return Localization.TF("свободно перед запуском: {0}, перезаписано: {1}", SizeText(freeAtStart), SizeText(written))
        End If
        If verdict.StartsWith("backup:", StringComparison.Ordinal) Then
            Dim isDated As Boolean = False
            Dim generation, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks As Long?
            BackupCommandLine.TryParseVerdict(verdict, isDated, generation, retiredGen, retiredCount, keptCount, keepDays, monthlyKept, skippedLinks)
            If isDated AndAlso keepDays.HasValue AndAlso keptCount.HasValue AndAlso retiredCount.HasValue Then
                If monthlyKept.HasValue Then
                    Return Localization.TF("за {0} дн. + 1-я в месяце: сохранено {1}, удалено {2}, месячных {3}",
                                           keepDays.Value, keptCount.Value, retiredCount.Value, monthlyKept.Value)
                End If
                Return Localization.TF("за {0} дн.: сохранено {1}, удалено {2}",
                                       keepDays.Value, keptCount.Value, retiredCount.Value)
            End If
            If generation.HasValue Then
                If retiredGen.HasValue AndAlso retiredGen.Value > 0 Then
                    Return Localization.TF("копия {0}, заменена {1}", generation.Value, retiredGen.Value)
                End If
                Return Localization.TF("копия {0}", generation.Value)
            End If
            Return ""
        End If
        If verdict = "recycle" Then Return Localization.T("в Корзину")
        If verdict = "mixed" Then Return Localization.T("частично в Корзину, частично безвозвратно")
        If verdict = "permanent:BinDidNotTakeIt" Then
            Return Localization.TF("безвозвратно - {0}", Localization.T("Корзина не приняла файл"))
        End If
        If verdict.StartsWith("permanent:", StringComparison.Ordinal) Then
            Dim reason As PermanentReason
            If [Enum].TryParse(verdict.Substring("permanent:".Length), reason) Then
                Return Localization.TF("безвозвратно - {0}", ReasonText(reason))
            End If
        End If
        Return ""
    End Function

    ''' <summary>Integer formatted with the current culture's group separators (e.g. "7 870" or "7,870").</summary>
    Friend Function FormatCount(count As Long) As String
        Return count.ToString("N0", CultureInfo.CurrentCulture)
    End Function

    ''' <summary>File count with locale thousands separators and proper plural form across all 13 UI languages.</summary>
    Friend Function FileCountText(count As Long) As String
        Dim formatted As String = FormatCount(count)
        Dim absCount As Long = Math.Abs(count)
        Dim code As String = Localization.CurrentCode
        If String.Equals(code, "ru", StringComparison.Ordinal) OrElse String.Equals(code, "uk", StringComparison.Ordinal) Then
            Dim m10 As Long = absCount Mod 10L
            Dim m100 As Long = absCount Mod 100L
            If m10 = 1L AndAlso m100 <> 11L Then Return Localization.TF("{0} файл", formatted)
            If m10 >= 2L AndAlso m10 <= 4L AndAlso (m100 < 12L OrElse m100 > 14L) Then Return Localization.TF("{0} файла", formatted)
            Return Localization.TF("{0} файлов", formatted)
        End If
        If String.Equals(code, "ar", StringComparison.Ordinal) Then
            If absCount = 1L Then Return Localization.TF("{0} файл", formatted)
            If absCount >= 2L AndAlso absCount <= 10L Then Return Localization.TF("{0} файла", formatted)
            Return Localization.TF("{0} файлов", formatted)
        End If
        If absCount = 1L Then Return Localization.TF("{0} файл", formatted)
        Return Localization.TF("{0} файлов", formatted)
    End Function

    ''' <summary>The details-pane row caption matching the kind of recorded verdict (backup, fill, or Recycle Bin).</summary>
    Friend Function VerdictCaption(verdict As String) As String
        If Not String.IsNullOrEmpty(verdict) Then
            If verdict.StartsWith("backup:", StringComparison.Ordinal) Then Return Localization.T("Резервная копия")
            Dim freeAtStart, written As Long
            If FillCommandLine.TryReadVerdict(verdict, freeAtStart, written) Then Return Localization.T("Заполнение места")
        End If
        Return Localization.T("Корзина")
    End Function

    ''' <summary>A size as a person reads it: gigabytes with one decimal from 1 GB up, whole megabytes below (binary units).</summary>
    Friend Function SizeText(bytes As Long) As String
        Const Megabyte As Double = 1024.0 * 1024.0
        Const Gigabyte As Double = Megabyte * 1024.0
        Dim value As Double = Math.Max(0L, bytes)
        If value >= Gigabyte Then Return Localization.TF("{0} ГБ", (value / Gigabyte).ToString("0.0", CultureInfo.CurrentCulture))
        Return Localization.TF("{0} МБ", Math.Round(value / Megabyte).ToString("0", CultureInfo.CurrentCulture))
    End Function

    ' --- a row of the page -----------------------------------------------------------------------------

    ''' <summary>The operation's name cell on the page: prefixed with "! " while a run was skipped since the last success.</summary>
    Friend Function RowTitleText(op As ScheduledOperation) As String
        Return If(op.Record.SkippedSinceSuccess, "! " & op.DisplayName(), op.DisplayName())
    End Function

    Friend Function ShortLocation(location As ScheduledLocation) As String
        If location.Kind = ScheduledLocationKind.Drive Then
            Return If(location.ResourceName.Length > 0, Localization.TF("Через Google Drive: {0}", location.ResourceName), Localization.T("Через Google Drive"))
        End If
        Return location.Describe()
    End Function

    ''' <summary>What the operation reads, as a row shows it: the backup set, or the source location.</summary>
    Friend Function ShortSource(op As ScheduledOperation) As String
        If op.IsBackupSet Then Return Localization.TF("Набор FileDO «{0}»", op.BackupSetName)
        Return ShortLocation(op.Source)
    End Function

    ''' <summary>"source -> target", or just the source for a delete.</summary>
    Friend Function WhereText(op As ScheduledOperation) As String
        If Not op.NeedsDestination Then Return ShortSource(op)
        Return ShortSource(op) & " -> " & ShortLocation(op.Destination)
    End Function

    ''' <summary>True when a recorded verdict describes a delete destination (Recycle Bin, mixed, or permanent).</summary>
    Friend Function IsDeleteVerdict(verdict As String) As Boolean
        If String.IsNullOrEmpty(verdict) Then Return False
        Return String.Equals(verdict, "recycle", StringComparison.Ordinal) OrElse
               String.Equals(verdict, "mixed", StringComparison.Ordinal) OrElse
               verdict.StartsWith("permanent:", StringComparison.Ordinal)
    End Function

    ''' <summary>The "last result" column. A failed run says to open the history (7.1).</summary>
    Friend Function LastResultText(state As ScheduledOperationState, Optional lastVerdict As String = "") As String
        If state.IsRunning Then Return Localization.T("Выполняется..")
        If state.IsQueued Then Return Localization.T("Ждёт очереди")
        If state.UnreachableServiceLetter.Length > 0 Then
            Return Localization.TF("Служба не может обратиться к диску {0}; используйте сетевой путь {1}.",
                                   Localization.LtrValue(state.UnreachableServiceLetter), Localization.LtrValue("\\server\share"))
        End If
        Dim op As ScheduledOperation = state.Operation
        Select Case op.Halt
            Case ScheduledHalt.Wall
                Return Localization.TF("Остановлена: {0}", DescribeDetail(op.HaltDetail))
            Case ScheduledHalt.ResourceRemoved
                Return Localization.TF("Остановлена: {0}", DescribeDetail("resource-removed|" & op.HaltDetail))
            Case ScheduledHalt.InvalidDefinition
                Return Localization.TF("Остановлена: {0}", DescribeDetail("invalid-definition"))
        End Select
        Dim record As ScheduledRunRecord = op.Record
        ' The exclamation mark of a skipped run is on the name cell (RowTitleText), once; the result column only words the last run.
        Select Case record.LastOutcome
            Case ScheduledRunOutcome.None : Return Localization.T("Ещё не запускалась")
            Case ScheduledRunOutcome.Ok
                Dim text As String = Localization.TF("Выполнено: {0}", FileCountText(record.LastFileCount))
                If IsDeleteVerdict(lastVerdict) Then
                    Dim verdict As String = RecordedVerdictText(lastVerdict)
                    If verdict.Length > 0 Then text &= " (" & verdict & ")"
                End If
                Return text
            Case ScheduledRunOutcome.Skipped : Return Localization.T("Пропущена: устройство не в сети")
            Case ScheduledRunOutcome.Cancelled : Return Localization.T("Прервана")
            Case ScheduledRunOutcome.Refused : Return Localization.T("Не запущена: определение не прошло проверку")
            Case Else
                Dim named As String = NamedFileFailure(record)
                If named.Length > 0 Then Return named
                Return Localization.T("Последний запуск не удался. Откройте журнал, чтобы увидеть подробности.")
        End Select
    End Function

    ''' <summary>FMSWIN-0932: the sentence of a failed run whose recorded failure names a file and what happened to it
    ''' ("locked" / "changed" plus a path), composed now from the code and the path; "" for any other record.</summary>
    Friend Function NamedFileFailure(record As ScheduledRunRecord) As String
        If record Is Nothing OrElse record.LastOutcome <> ScheduledRunOutcome.Failed Then Return ""
        Dim code As String = ""
        Dim argument As String = ""
        SplitDetail(record.LastError, code, argument)
        If argument.Length = 0 OrElse (code <> "locked" AndAlso code <> "changed" AndAlso
                                    Not code.StartsWith("backup-incomplete", StringComparison.Ordinal)) Then Return ""
        Return DescribeDetail(record.LastError)
    End Function

    ' --- the history -----------------------------------------------------------------------------------

    Friend Function TriggerText(trigger As String) As String
        Select Case trigger
            Case "runNow" : Return Localization.T("Вручную")
            Case "runAll" : Return Localization.T("Запустить все")
            Case "catchUp" : Return Localization.T("С опозданием")
            Case Else : Return Localization.T("По расписанию")
        End Select
    End Function

    ''' <summary>The entries a backup left out, one sentence per line; "" when there are none.</summary>
    Friend Function LeftOutText(entry As JournalEntry) As String
        Return String.Join(Environment.NewLine, entry.LeftOut.Select(Function(item) DescribeDetail(item)))
    End Function

    ''' <summary>One history row's result column, from the persisted entry.</summary>
    Friend Function HistoryResultText(entry As JournalEntry, Optional includeBackupRetention As Boolean = True) As String
        If entry.Kind = "note" Then
            Select Case entry.Code
                Case "missed" : Return Localization.TF("Пропущено: время запуска ({0}) прошло, пока программа {1} была закрыта", WhenOf(entry.Detail), Localization.HostName())
                Case "late" : Return Localization.TF("Выполняется с опозданием: запуск был назначен на {0}", WhenOf(entry.Detail))
                Case "busy" : Return Localization.T("Отклонено: эта операция уже выполняется или ждёт очереди")
                Case "paused" : Return Localization.T("Расписание приостановлено.")
                Case "resumed" : Return If(String.IsNullOrEmpty(entry.OperationId), Localization.T("Расписание возобновлено."),
                                            Localization.T("Возобновлена: причина остановки устранена"))
                Case "request-expired" : Return Localization.T("Срок действия запроса на запуск истёк.")
                Case "request-unsupported" : Return Localization.T("Запрос на запуск не поддерживается.")
                Case "request-unknown-operation" : Return Localization.T("Операция не найдена в текущем списке операций.")
                Case Else : Return entry.Code
            End Select
        End If
        Select Case entry.Code
            Case "ok"
                Dim text As String = If(entry.Skipped > 0,
                    Localization.TF("Выполнено: {0}, пропущено: {1}", FileCountText(entry.Count), FormatCount(entry.Skipped)),
                    Localization.TF("Выполнено: {0}", FileCountText(entry.Count)))
                Dim isBackupVerdict As Boolean = Not String.IsNullOrEmpty(entry.Verdict) AndAlso
                    entry.Verdict.StartsWith("backup:", StringComparison.Ordinal)
                If includeBackupRetention OrElse Not isBackupVerdict Then
                    Dim verdict As String = RecordedVerdictText(entry.Verdict)
                    If verdict.Length > 0 Then text &= " (" & verdict & ")"
                End If
                Return text
            Case "failed"
                Dim text As String = Localization.TF("С ошибками: {0}; выполнено: {1}", FormatCount(entry.Failed), FileCountText(entry.Count))
                Dim first As String = DescribeDetail(entry.Detail)
                If first.Length > 0 Then text &= ". " & first
                Return text
            Case "skipped" : Return Localization.TF("Пропущено: {0}", DescribeDetail(entry.Detail))
            Case "wall" : Return Localization.TF("Остановлено: {0}", DescribeDetail(entry.Detail))
            Case "refused" : Return Localization.TF("Не запущено: {0}", DescribeDetail(entry.Detail))
            Case "cancelled" : Return Localization.T("Прервано")
            Case Else : Return entry.Code
        End Select
    End Function

    Private Function WhenOf(isoTime As String) As String
        Dim value As DateTime? = ScheduledJson.ParseTime(isoTime)
        Return If(value.HasValue, ShortDateTimeText(value.Value), isoTime)
    End Function

    ''' <summary>The tray item's hint: the last failure in one line.</summary>
    Friend Function FailureHint(info As ScheduledFailureInfo) As String
        If info Is Nothing Then Return ""
        Dim reason As String = DescribeDetail(info.Detail)
        Return If(reason.Length > 0,
                  Localization.TF("{0}: {1}", info.OperationName, reason),
                  Localization.TF("{0}: последний запуск не удался", info.OperationName))
    End Function

End Module
