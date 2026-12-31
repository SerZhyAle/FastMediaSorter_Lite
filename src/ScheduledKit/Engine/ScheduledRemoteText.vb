#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization

''' <summary>
''' Plain-word localized descriptions and refusal formatting for remote schedule requests
''' (DEVICE-EXCHANGE 1.15 items FQ-FU, FMSWIN-0887).
''' Uses only <see cref="Localization.T"/> / <see cref="Localization.TF"/> and
''' <see cref="ConnectionDiagnosisLocalization.GetMessageText"/>; never concatenates translated fragments.
''' </summary>
Friend Module ScheduledRemoteText

    Friend Function DescribeReplyFailure(reply As RemoteScheduleReply,
                                         Optional definition As RemoteScheduleDefinition = Nothing) As String
        If reply Is Nothing Then
            Return ConnectionDiagnosisLocalization.GetMessageText("refused")
        End If

        Select Case reply.Kind
            Case RemoteScheduleReplyKind.Offline
                Return Localization.T("Поток управления с сервером не подключён.")
            Case RemoteScheduleReplyKind.ServerUnsupported
                Return Localization.T("Этот сервер обмена не поддерживает удалённые расписания.")
            Case RemoteScheduleReplyKind.MissingOwnKey
                Return Localization.T("Отсутствует собственный ключ шифрования этого устройства.")
            Case RemoteScheduleReplyKind.TargetE2eMissing
                Return ConnectionDiagnosisLocalization.GetMessageText("e2e-missing")
            Case RemoteScheduleReplyKind.TargetKeyChanged
                Return ConnectionDiagnosisLocalization.GetMessageText("key-changed")
            Case RemoteScheduleReplyKind.SealedFailed
                Return ConnectionDiagnosisLocalization.GetMessageText("sealed-failed")
            Case RemoteScheduleReplyKind.PayloadTooLarge
                Return Localization.T("Расписание слишком велико для отправки на другое устройство.")
            Case RemoteScheduleReplyKind.ProtocolError
                Return Localization.T("Ответ другого устройства не удалось прочитать.")
            Case RemoteScheduleReplyKind.Timeout
                Return ItemFuText("timeout")
            Case RemoteScheduleReplyKind.TargetUnsupported
                Return AppendMemberDetail(ItemFuText("unsupported"), reply.Member, definition, True)
            Case RemoteScheduleReplyKind.RefusedByServer
                Dim reason As String = If(reply.Reason, String.Empty).Trim().ToLowerInvariant()
                If String.Equals(reason, "not-permitted", StringComparison.Ordinal) Then
                    ' DEVICE-EXCHANGE 1.15 item FU: clear server not-permitted is the existing guest row.
                    Return ConnectionDiagnosisLocalization.GetMessageText("not-permitted")
                End If
                If String.Equals(reason, "unavailable", StringComparison.Ordinal) Then
                    Return ItemFuText("unavailable")
                End If
                If String.Equals(reason, "unsupported", StringComparison.Ordinal) Then
                    Return ItemFuText("unsupported")
                End If
                Return ConnectionDiagnosisLocalization.GetMessageText("refused")
            Case RemoteScheduleReplyKind.RefusedByTarget
                Dim reason As String = If(reply.Reason, String.Empty).Trim().ToLowerInvariant()
                Dim baseText As String = ItemFuText(reason)
                If String.IsNullOrEmpty(baseText) Then
                    Return ConnectionDiagnosisLocalization.GetMessageText("refused")
                End If
                If String.IsNullOrEmpty(reply.Member) Then Return baseText
                Return AppendMemberDetail(baseText, reply.Member, definition,
                                          String.Equals(reason, "unsupported", StringComparison.Ordinal))
            Case Else
                Return ConnectionDiagnosisLocalization.GetMessageText("refused")
        End Select
    End Function

    Friend Function ItemFuText(reason As String) As String
        Select Case If(reason, String.Empty).Trim().ToLowerInvariant()
            Case "unavailable"
                Return Localization.T("Другое устройство сейчас недоступно. Расписание можно запросить у него, только пока оно в сети.")
            Case "not-permitted"
                Return Localization.T("Другое устройство не принимает расписания от других устройств. Включите это в его настройках.")
            Case "unsupported"
                Return Localization.T("Другое устройство не может это сделать: оно не принимает расписания от других устройств или не выполняет такой вид расписания.")
            Case "declined"
                Return Localization.T("Другое устройство не приняло этот запрос.")
            Case "invalid-payload"
                Return Localization.T("Другое устройство не смогло использовать это расписание: какая-то его часть отсутствует, выходит за допустимые пределы или не понята.")
            Case "not-found"
                Return Localization.T("У другого устройства нет этого расписания или этой папки.")
            Case "pin-required"
                Return Localization.T("Папка из этого расписания закрыта PIN-кодом, которого нет у другого устройства. Откройте папку на том устройстве один раз и введите PIN-код там.")
            Case "timeout"
                Return Localization.T("Другое устройство не ответило вовремя. Если оно ждёт подтверждения, подтвердите на том устройстве.")
            Case Else
                Return String.Empty
        End Select
    End Function

    Private Function AppendMemberDetail(baseText As String, member As String,
                                        definition As RemoteScheduleDefinition, isUnsupported As Boolean) As String
        If String.IsNullOrWhiteSpace(member) Then Return baseText
        Dim detail As String = DescribeMember(member, definition)
        Dim partLine As String = If(isUnsupported,
                                    Localization.TF("Неподдерживаемая часть: {0}.", detail),
                                    Localization.TF("Проблемная часть: {0}.", detail))
        Return Localization.TF("{0} {1}", baseText, partLine)
    End Function

    Friend Function DescribeMember(member As String, Optional definition As RemoteScheduleDefinition = Nothing) As String
        Dim m As String = If(member, String.Empty).Trim().ToLowerInvariant()
        Select Case m
            Case "definition.conflict"
                If definition IsNot Nothing AndAlso String.Equals(definition.Conflict, "keep-both", StringComparison.OrdinalIgnoreCase) Then
                    Return Localization.T("правило при совпадении имён (сохранять оба файла)")
                End If
                Return Localization.T("правило при совпадении имён")
            Case "definition.deleteoriginalsafterverify"
                Return Localization.T("проверка перед удалением исходных файлов")
            Case "definition.conditions.excludemask"
                Return Localization.T("маска исключения файлов")
            Case "definition.conditions.includehidden"
                Return Localization.T("включение скрытых файлов")
            Case "definition.action"
                If definition IsNot Nothing AndAlso String.Equals(definition.Action, "backup", StringComparison.OrdinalIgnoreCase) Then
                    Return Localization.T("вид действия (резервное копирование)")
                End If
                Return Localization.T("вид действия")
            Case "definition.keepcount"
                Return Localization.T("число хранимых копий")
            Case "definition.sealed"
                Return Localization.T("защищённая паролем резервная копия")
            Case "definition.source", "definition.source.resourceid", "definition.source.path", "definition.source.deviceid"
                Return Localization.T("папка-источник")
            Case "definition.destination", "definition.destination.resourceid", "definition.destination.path", "definition.destination.deviceid"
                Return Localization.T("папка назначения")
            Case "definition.at", "definition.at.hour", "definition.at.minute"
                Return Localization.T("время запуска")
            Case "definition.intervalminutes"
                Return Localization.T("интервал повтора")
            Case "definition.filetypes"
                Return Localization.T("выбранные типы файлов")
            Case "definition.timefilter"
                Return Localization.T("фильтр по времени")
            Case "definition.conditions", "definition.conditions.namemask", "definition.conditions.minagehours",
                 "definition.conditions.maxagehours", "definition.conditions.minsizebytes", "definition.conditions.maxsizebytes"
                Return Localization.T("условия отбора файлов")
            Case "definition.name"
                Return Localization.T("название операции")
            Case "definition.enabled"
                Return Localization.T("включение расписания")
            Case "operationid"
                Return Localization.T("выбранное расписание")
            Case Else
                Return Localization.T("дополнительный параметр расписания")
        End Select
    End Function

    Friend Function DescribeAction(action As String) As String
        Select Case If(action, String.Empty).Trim().ToLowerInvariant()
            Case "copy" : Return Localization.T("Копирование")
            Case "move" : Return Localization.T("Перенос")
            Case "delete" : Return Localization.T("Удаление")
            Case "archive" : Return Localization.T("Архивация")
            Case "backup" : Return Localization.T("Резервная копия")
            Case Else : Return If(action, String.Empty)
        End Select
    End Function

    Friend Function DescribeLocation(loc As RemoteScheduleLocation,
                                     Optional places As IReadOnlyList(Of RemoteSchedulePlace) = Nothing) As String
        If loc Is Nothing Then Return "-"
        If loc.IsLocal Then Return If(String.IsNullOrEmpty(loc.LocalLabel), "-", loc.LocalLabel)
        Dim baseName As String = loc.ResourceId
        If places IsNot Nothing Then
            For Each p As RemoteSchedulePlace In places
                If String.Equals(p.ResourceId, loc.ResourceId, StringComparison.Ordinal) AndAlso
                   Not String.IsNullOrWhiteSpace(p.Name) Then
                    baseName = p.Name
                    Exit For
                End If
            Next
        End If
        If String.IsNullOrEmpty(baseName) Then Return "-"
        If String.IsNullOrEmpty(loc.Path) Then Return baseName
        Return baseName & "/" & loc.Path
    End Function

    Friend Function DescribeSchedule(def As RemoteScheduleDefinition) As String
        If def Is Nothing Then Return "-"
        Dim h As Integer = def.AtHour.GetValueOrDefault(0)
        Dim m As Integer = def.AtMinute.GetValueOrDefault(0)
        Dim atText As String = h.ToString("00", CultureInfo.InvariantCulture) & ":" & m.ToString("00", CultureInfo.InvariantCulture)
        Dim intervalMin As Integer = Math.Max(15, def.IntervalMinutes.GetValueOrDefault(1440))
        Return Localization.TF("Каждый день в {0}, повтор каждые {1} мин.", atText, intervalMin)
    End Function

    Friend Function DescribeOutcome(outcome As String) As String
        Select Case If(outcome, String.Empty).Trim().ToLowerInvariant()
            Case "ok" : Return Localization.T("выполнено")
            Case "failed" : Return Localization.T("ошибка")
            Case "refused" : Return Localization.T("отказано")
            Case "skipped" : Return Localization.T("пропущено")
            Case "cancelled" : Return Localization.T("отменено")
            Case Else : Return "-"
        End Select
    End Function

    ''' <summary>The sentence for a cause token of DEVICE-EXCHANGE 1.50 item JJ. Empty for no token and for one this
    ''' build does not know: the caller then keeps its halt or outcome words and never shows the token.</summary>
    Friend Function DescribeReason(token As String) As String
        Select Case RemoteScheduleReasons.Known(token)
            Case RemoteScheduleReasons.SourceMissing
                Return Localization.T("исходной папки нет на другом устройстве")
            Case RemoteScheduleReasons.SourceUnreachable
                Return Localization.T("другое устройство не может открыть исходную папку")
            Case RemoteScheduleReasons.SourceDenied
                Return Localization.T("у другого устройства нет нужного доступа к исходной папке")
            Case RemoteScheduleReasons.DestinationMissing
                Return Localization.T("папки назначения нет на другом устройстве")
            Case RemoteScheduleReasons.DestinationUnreachable
                Return Localization.T("другое устройство не может открыть папку назначения")
            Case RemoteScheduleReasons.DestinationDenied
                Return Localization.T("у другого устройства нет нужного доступа к папке назначения")
            Case RemoteScheduleReasons.ResourceRemoved
                Return Localization.T("папка этого расписания удалена из списка ресурсов на другом устройстве")
            Case RemoteScheduleReasons.PinRequired
                Return Localization.T("на другом устройстве нужно заново ввести PIN-код папки")
            Case RemoteScheduleReasons.PermissionRequired
                Return Localization.T("на другом устройстве нужно дать разрешение, сохранить пароль или войти в учётную запись")
            Case RemoteScheduleReasons.DiskFull
                Return Localization.T("не хватает свободного места")
            Case RemoteScheduleReasons.InvalidDefinition
                Return Localization.T("операция на другом устройстве не прошла проверку: откройте и исправьте её там")
            Case Else
                Return String.Empty
        End Select
    End Function

    ''' <summary>The cause of a halted operation, empty when it is not halted or the cause is unknown. The halt value
    ''' "resource-removed" is its own cause when the answer carries no token.</summary>
    Friend Function DescribeHaltReason(state As RemoteScheduleState) As String
        If Not IsHalted(state) Then Return String.Empty
        Dim reason As String = DescribeReason(state.HaltReason)
        If reason.Length = 0 AndAlso
           String.Equals(state.Halt, RemoteScheduleReasons.ResourceRemoved, StringComparison.OrdinalIgnoreCase) Then
            reason = DescribeReason(RemoteScheduleReasons.ResourceRemoved)
        End If
        Return reason
    End Function

    ''' <summary>The "last run" cell of a remote operation: a halted one says it is stopped and why.</summary>
    Friend Function DescribeLastRun(state As RemoteScheduleState) As String
        If state Is Nothing Then Return "-"
        If Not IsHalted(state) Then Return DescribeOutcome(state.LastOutcome)
        Dim reason As String = DescribeHaltReason(state)
        If reason.Length = 0 Then Return Localization.T("Остановлена")
        Return Localization.TF("Остановлена: {0}", reason)
    End Function

    Private Function IsHalted(state As RemoteScheduleState) As Boolean
        If state Is Nothing Then Return False
        Return String.Equals(state.Halt, "stopped", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(state.Halt, RemoteScheduleReasons.ResourceRemoved, StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Function DescribeTrigger(trigger As String) As String
        Select Case If(trigger, String.Empty).Trim().ToLowerInvariant()
            Case "run-now" : Return Localization.T("по запросу «Запустить сейчас»")
            Case "catch-up" : Return Localization.T("догоняющий запуск")
            Case Else : Return Localization.T("по расписанию")
        End Select
    End Function

    Friend Function DescribeOperationTitle(op As RemoteScheduleOperation,
                                           Optional places As IReadOnlyList(Of RemoteSchedulePlace) = Nothing) As String
        If op Is Nothing OrElse op.Definition Is Nothing Then Return "-"
        If Not String.IsNullOrWhiteSpace(op.Definition.Name) Then Return op.Definition.Name
        Dim act As String = DescribeAction(op.Definition.Action)
        Dim src As String = DescribeLocation(op.Definition.Source, places)
        If String.Equals(op.Definition.Action, "delete", StringComparison.OrdinalIgnoreCase) Then
            Return Localization.TF("{0}: {1}", act, src)
        End If
        Dim dst As String = DescribeLocation(op.Definition.Destination, places)
        Return Localization.TF("{0}: {1} -> {2}", act, src, dst)
    End Function

    Friend Function DescribeHistoryRun(run As RemoteScheduleHistoryRun) As String
        If run Is Nothing Then Return "-"
        Dim line As String = Localization.TF("{0} - {1} ({2}, файлов: {3}, ошибок: {4})",
                                             Localization.LtrValue(run.StartedAt),
                                             DescribeOutcome(run.Outcome),
                                             DescribeTrigger(run.Trigger),
                                             run.Files,
                                             run.Failed)
        Dim reason As String = DescribeReason(run.Reason)
        If reason.Length = 0 Then Return line
        Return Localization.TF("{0} {1}", line, Localization.TF("Причина: {0}.", reason))
    End Function

    ''' <summary>A daily time typed as HH:mm or H:mm, in minutes after midnight (FMSWIN-0943: moved here from the Share
    ''' Manager's schedule verbs, which still use it, so the remote editor of the library reads the same rule).</summary>
    Friend Function ResolveDailyMinutes(text As String, ByRef minutes As Integer) As Boolean
        minutes = 0
        If String.IsNullOrWhiteSpace(text) Then Return False
        Dim parsed As DateTime
        Dim formats As String() = {"HH:mm", "H:mm"}
        If Not DateTime.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            Return False
        End If
        minutes = parsed.Hour * 60 + parsed.Minute
        Return True
    End Function
End Module
#End If
