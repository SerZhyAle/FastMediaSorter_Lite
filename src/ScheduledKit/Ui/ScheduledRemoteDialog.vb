Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>
''' Guided Sza.UiKit dialogs for inspecting and managing scheduled operations on another device
''' of the exchange account (DEVICE-EXCHANGE 1.15 items FQ-FV, FMSWIN-0887).
''' </summary>
Friend NotInheritable Class ScheduledRemoteDialog

    Private Sub New()
    End Sub

    ''' <summary>The program display label of a device of the account, given by the host (DEVICE-EXCHANGE item JA, rule DN-3);
    ''' Nothing = fall back to the raw product only when the device has no name.</summary>
    Friend Shared Property ProgramLabel As Func(Of ExchangeDeviceRecord, String)

    Friend Shared Function DeviceLabel(device As ExchangeDeviceRecord) As String
        If device Is Nothing Then Return "-"
        Dim program As String = If(ProgramLabel Is Nothing, String.Empty, If(ProgramLabel.Invoke(device), String.Empty).Trim())
        If String.IsNullOrWhiteSpace(device.DeviceName) Then
            If program.Length > 0 Then Return program
            If Not String.IsNullOrWhiteSpace(device.Product) Then Return device.Product
            Return device.DeviceId
        End If
        If program.Length = 0 Then Return device.DeviceName
        Return device.DeviceName & " - " & program
    End Function

    ''' <summary>The presence words of a device of the account, given by the host (FMSWIN-0943: the Share Manager's
    ''' device text); Nothing = the device's label alone.</summary>
    Friend Shared Property PresenceText As Func(Of ExchangeDeviceRecord, String)

    Private Shared Function DeviceChoiceText(dev As ExchangeDeviceRecord) As String
        Dim presence As String = If(PresenceText Is Nothing, "", PresenceText.Invoke(dev))
        If String.IsNullOrEmpty(presence) Then Return DeviceLabel(dev)
        Return Localization.TF("{0}: {1}", DeviceLabel(dev), presence)
    End Function

    Friend Shared Function BuildDevicePicker(devices As IReadOnlyList(Of ExchangeDeviceRecord),
                                             onChosen As Action(Of ExchangeDeviceRecord)) As EditorDialog
        Dim list As IReadOnlyList(Of ExchangeDeviceRecord) = If(devices, Array.Empty(Of ExchangeDeviceRecord)())
        Dim defaultId As String = If(list.Count > 0, list(0).DeviceId, String.Empty)
        Dim d As New DraftValues()

        Dim group As New SettingGroup("remote-device-group", Localization.T("Выберите устройство")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("remote-device-intro", String.Empty) With {
                    .Value = Function() Localization.T("Показывает, запускает и сохраняет операции на выбранном устройстве через сервер обмена.")},
                New ChoiceSetting("remote-device-id", Localization.T("Устройство")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function() defaultId,
                    .Choices = Function() list.Select(
                        Function(dev) New ChoiceItem(dev.DeviceId,
                            DeviceChoiceText(dev))).ToArray()}}}

        Return New EditorDialog("scheduled-remote-picker", Localization.T("Расписание на другом устройстве"),
                                New SettingGroup() {group},
                                Function(values, ct)
                                    If list.Count = 0 Then
                                        Return Task.FromResult(DraftResult.Refused(Localization.T("В учётной записи пока нет других устройств.")))
                                    End If
                                    Dim pickedId As String = If(values.IsChanged("remote-device-id"),
                                                                values.Get(Of String)("remote-device-id"),
                                                                defaultId)
                                    Dim match As ExchangeDeviceRecord = list.FirstOrDefault(
                                        Function(x) String.Equals(x.DeviceId, pickedId, StringComparison.Ordinal))
                                    If match Is Nothing Then match = list(0)
                                    onChosen?.Invoke(match)
                                    Return Task.FromResult(DraftResult.Applied)
                                End Function) With {
            .Draft = d,
            .Width = DialogWidth.Medium,
            .Flow = GroupFlow.OneColumn,
            .HelpSurface = "scheduled-manager",
            .SaveCaption = Localization.T("Открыть"),
            .InitialFocus = "remote-device-id"}
    End Function

    Friend Shared Function BuildOperationsDialog(targetDevice As ExchangeDeviceRecord,
                                                 places As IReadOnlyList(Of RemoteSchedulePlace),
                                                 operations As IReadOnlyList(Of RemoteScheduleOperation),
                                                 truncated As Boolean,
                                                 onCreate As Func(Of IPageSession, Task),
                                                 onRun As Func(Of RemoteScheduleOperation, Task),
                                                 onHistory As Func(Of RemoteScheduleOperation, Task),
                                                 onDelete As Func(Of RemoteScheduleOperation, Task)) As EditorDialog
        Dim targetLabel As String = DeviceLabel(targetDevice)
        Dim opsList As IReadOnlyList(Of RemoteScheduleOperation) = If(operations, Array.Empty(Of RemoteScheduleOperation)())

        Dim selectedOp As Func(Of CommandContext, RemoteScheduleOperation) =
            Function(c)
                If c Is Nothing OrElse c.SelectedRows.Count <> 1 Then Return Nothing
                Return TryCast(c.SelectedRows(0), RemoteScheduleOperation)
            End Function

        Dim spec As New ListSpec(Of RemoteScheduleOperation)(
            "scheduled-remote-ops-list",
            Function(op) op.OperationId,
            Function(ct) Task.FromResult(opsList)) With {
            .MultiSelect = False,
            .Empty = Function() New EmptyState(Localization.TF("На устройстве {0} пока нет операций по расписанию.", targetLabel)) With {
                .Glyph = "app.schedule"},
            .Columns = New ListColumn(Of RemoteScheduleOperation)() {
                New ListColumn(Of RemoteScheduleOperation)("name", Localization.T("Название"),
                    Function(op) ScheduledRemoteText.DescribeOperationTitle(op, places)) With {
                    .MinWidth = 160, .Weight = 2, .Required = True},
                New ListColumn(Of RemoteScheduleOperation)("action", Localization.T("Действие"),
                    Function(op) ScheduledRemoteText.DescribeAction(op.Definition.Action)) With {
                    .MinWidth = 100, .Weight = 0, .Priority = 3},
                New ListColumn(Of RemoteScheduleOperation)("schedule", Localization.T("Расписание"),
                    Function(op) ScheduledRemoteText.DescribeSchedule(op.Definition)) With {
                    .MinWidth = 150, .Weight = 1.5, .Priority = 1},
                New ListColumn(Of RemoteScheduleOperation)("last", Localization.T("Последний запуск"),
                    Function(op) ScheduledRemoteText.DescribeLastRun(op.State)) With {
                    .MinWidth = 140, .Weight = 1.5, .Priority = 2}},
            .Commands = New KitCommand() {
                New KitCommand("remote-sched-create", Localization.T("Создать операцию.."),
                    Async Function(c)
                        If onCreate IsNot Nothing Then Await onCreate.Invoke(c.Session)
                    End Function) With {
                    .Glyph = "action.add", .Rank = CommandRank.Primary, .Place = CommandPlace.Bar},
                New KitCommand("remote-sched-run", Localization.T("Запустить сейчас"),
                    Async Function(c)
                        Dim op As RemoteScheduleOperation = selectedOp(c)
                        If op IsNot Nothing AndAlso onRun IsNot Nothing Then Await onRun.Invoke(op)
                    End Function) With {
                    .Glyph = "action.run", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
                New KitCommand("remote-sched-history", Localization.T("История"),
                    Async Function(c)
                        Dim op As RemoteScheduleOperation = selectedOp(c)
                        If op IsNot Nothing AndAlso onHistory IsNot Nothing Then Await onHistory.Invoke(op)
                    End Function) With {
                    .Glyph = "source.recent", .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
                New KitCommand("remote-sched-delete", Localization.T("Удалить"),
                    Async Function(c)
                        Dim op As RemoteScheduleOperation = selectedOp(c)
                        If op IsNot Nothing AndAlso onDelete IsNot Nothing Then Await onDelete.Invoke(op)
                    End Function) With {
                    .Glyph = "action.delete", .Rank = CommandRank.Destructive,
                    .NeedsSelection = True, .SingleSelection = True,
                    .Place = CommandPlace.Bar Or CommandPlace.RowMenu}}}

        Dim group As New SettingGroup("remote-ops", Localization.T("Операции устройства")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New InfoSetting("remote-ops-truncated", String.Empty) With {
                    .VisibleWhen = Function() truncated,
                    .Value = Function() Localization.T("Показано не всё: список сокращён из-за размера ответа."),
                    .Tone = Function() Tone.Warning},
                New ListSetting("remote-ops-list", Localization.T("Операции устройства")) With {
                    .List = spec, .MaxRows = 8}}}

        Return New EditorDialog("scheduled-remote-list",
                                Localization.TF("Расписание устройства: {0}", targetLabel),
                                New SettingGroup() {group},
                                Function(values, ct) Task.FromResult(DraftResult.Applied)) With {
            .Width = DialogWidth.Wide,
            .Flow = GroupFlow.OneColumn,
            .Resizable = True,
            .HelpSurface = "scheduled-manager",
            .Answers = New DialogAnswer() {
                New DialogAnswer("close", Localization.T("Закрыть"), AnswerRole.Cancel) With {.IsDefault = True}}}
    End Function

    Friend Shared Function BuildOperationEditor(targetDevice As ExchangeDeviceRecord,
                                                places As IReadOnlyList(Of RemoteSchedulePlace),
                                                existing As RemoteScheduleOperation,
                                                onSaveAsync As Func(Of String, RemoteScheduleDefinition, CancellationToken, Task(Of RemoteScheduleReply))) As EditorDialog
        Dim placeList As IReadOnlyList(Of RemoteSchedulePlace) = If(places, Array.Empty(Of RemoteSchedulePlace)())
        Dim targetLabel As String = DeviceLabel(targetDevice)
        Dim d As New DraftValues()

        Dim def As RemoteScheduleDefinition = If(existing IsNot Nothing, existing.Definition, New RemoteScheduleDefinition())
        Dim startAction As String = If(String.IsNullOrEmpty(def.Action), "copy", def.Action.Trim().ToLowerInvariant())
        Dim defaultSrcRes As String = If(def.Source IsNot Nothing AndAlso Not String.IsNullOrEmpty(def.Source.ResourceId),
                                         def.Source.ResourceId,
                                         If(placeList.Count > 0, placeList(0).ResourceId, String.Empty))
        Dim defaultDstRes As String = If(def.Destination IsNot Nothing AndAlso Not String.IsNullOrEmpty(def.Destination.ResourceId),
                                         def.Destination.ResourceId,
                                         If(placeList.Count > 1, placeList(1).ResourceId, defaultSrcRes))
        Dim startAt As String = def.AtHour.GetValueOrDefault(2).ToString("00", CultureInfo.InvariantCulture) & ":" &
                                def.AtMinute.GetValueOrDefault(0).ToString("00", CultureInfo.InvariantCulture)
        Dim startInterval As Integer = Math.Max(15, def.IntervalMinutes.GetValueOrDefault(1440))
        Dim startConflict As String = If(String.IsNullOrEmpty(def.Conflict), "skip", def.Conflict.Trim().ToLowerInvariant())
        Dim startVerify As Boolean = def.DeleteOriginalsAfterVerify.GetValueOrDefault(False)
        Dim startKeep As Integer = Math.Max(1, Math.Min(999, def.KeepCount.GetValueOrDefault(7)))
        Dim startEnabled As Boolean = def.Enabled.GetValueOrDefault(True)
        Dim startName As String = If(def.Name, String.Empty)
        Dim startSrcPath As String = If(def.Source IsNot Nothing, def.Source.Path, String.Empty)
        Dim startDstPath As String = If(def.Destination IsNot Nothing, def.Destination.Path, String.Empty)

        Dim currentAction As Func(Of String) = Function() DraftText(d, "action", startAction).ToLowerInvariant()
        Dim needsDest As Func(Of Boolean) = Function() Not String.Equals(currentAction(), "delete", StringComparison.Ordinal)
        Dim showsConflict As Func(Of Boolean) =
            Function()
                Dim a As String = currentAction()
                Return a = "copy" OrElse a = "move" OrElse a = "archive"
            End Function
        Dim showsVerify As Func(Of Boolean) = Function() String.Equals(currentAction(), "archive", StringComparison.Ordinal)
        Dim showsKeep As Func(Of Boolean) = Function() String.Equals(currentAction(), "backup", StringComparison.Ordinal)

        Dim placeChoices As Func(Of ChoiceItem()) =
            Function() placeList.Select(
                Function(p) New ChoiceItem(p.ResourceId,
                    If(p.[ReadOnly],
                       Localization.TF("{0} ({1})", p.Name, Localization.T("Только чтение")),
                       p.Name))).ToArray()

        Dim mainGroup As New SettingGroup("remote-what", Localization.T("Операция на другом устройстве")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New TextSetting("name", Localization.T("Название")) With {
                    .MaxLength = 80,
                    .Read = Function() startName},
                New ChoiceSetting("action", Localization.T("Действие")) With {
                    .Read = Function() startAction,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("copy", Localization.T("Копирование")),
                        New ChoiceItem("move", Localization.T("Перенос")),
                        New ChoiceItem("delete", Localization.T("Удаление")),
                        New ChoiceItem("archive", Localization.T("Архивация")),
                        New ChoiceItem("backup", Localization.T("Резервная копия"))}},
                New ChoiceSetting("source-place", Localization.T("Источник")) With {
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function() defaultSrcRes,
                    .Choices = placeChoices},
                New TextSetting("source-path", Localization.T("Подпапка (необязательно)")) With {
                    .Description = Localization.T("Оставьте пустым для корня выбранного места."),
                    .LtrValue = True,
                    .Read = Function() startSrcPath},
                New ChoiceSetting("dest-place", Localization.T("Назначение")) With {
                    .VisibleWhen = needsDest,
                    .Style = ChoiceStyle.DropDown,
                    .Read = Function() defaultDstRes,
                    .Choices = placeChoices},
                New TextSetting("dest-path", Localization.T("Подпапка (необязательно)")) With {
                    .VisibleWhen = needsDest,
                    .Description = Localization.T("Оставьте пустым для корня выбранного места."),
                    .LtrValue = True,
                    .Read = Function() startDstPath},
                New ChoiceSetting("conflict", Localization.T("Если имя занято")) With {
                    .VisibleWhen = showsConflict,
                    .Read = Function() startConflict,
                    .Choices = Function() New ChoiceItem() {
                        New ChoiceItem("skip", Localization.T("Пропускать")),
                        New ChoiceItem("overwrite", Localization.T("Перезаписывать")),
                        New ChoiceItem("keep-both", Localization.T("Оставлять оба"))}},
                New BoolSetting("verify-before-delete", Localization.T("Удалить исходные файлы после проверки архива")) With {
                    .VisibleWhen = showsVerify,
                    .Read = Function() startVerify},
                New NumberSetting("keep-count", Localization.T("Хранить копий")) With {
                    .VisibleWhen = showsKeep,
                    .Minimum = 1,
                    .Maximum = 999,
                    .Read = Function() startKeep}}}

        Dim schedGroup As New SettingGroup("remote-schedule", Localization.T("Расписание")) With {
            .InitiallyOpen = True,
            .Flow = GroupFlow.OneColumn,
            .Rows = New SettingBase() {
                New TextSetting("at", Localization.T("Время запуска (ЧЧ:ММ)")) With {
                    .Description = Localization.TF("Время на часах выбранного устройства ({0}).", targetLabel),
                    .LtrValue = True,
                    .Read = Function() startAt},
                New NumberSetting("interval", Localization.T("Повторять каждые (мин)")) With {
                    .Minimum = 15,
                    .Maximum = 525600,
                    .Read = Function() startInterval},
                New BoolSetting("enabled", Localization.T("Включено")) With {
                    .Read = Function() startEnabled}}}

        Return New EditorDialog("scheduled-remote-editor",
                                Localization.TF("Расписание устройства: {0}", targetLabel),
                                New SettingGroup() {mainGroup, schedGroup},
                                Async Function(values, ct) As Task(Of DraftResult)
                                    Dim atText As String = DraftText(values, "at", startAt)
                                    Dim mins As Integer
                                    If Not ScheduledRemoteText.ResolveDailyMinutes(atText, mins) Then
                                        Return DraftResult.Refused(Localization.T("Укажите время в формате ЧЧ:ММ (например, 02:00)."), "at")
                                    End If

                                    Dim chosenAction As String = DraftText(values, "action", startAction).Trim().ToLowerInvariant()
                                    Dim srcResId As String = DraftText(values, "source-place", defaultSrcRes).Trim()
                                    Dim srcPlace As RemoteSchedulePlace = FindPlace(placeList, srcResId)
                                    Dim srcDeviceId As String = If(srcPlace IsNot Nothing AndAlso Not String.IsNullOrEmpty(srcPlace.DeviceId),
                                                                   srcPlace.DeviceId, targetDevice.DeviceId)
                                    Dim srcPath As String = NormalizePath(DraftText(values, "source-path", startSrcPath))

                                    Dim payloadDef As New RemoteScheduleDefinition With {
                                        .Action = chosenAction,
                                        .Enabled = DraftBool(values, "enabled", startEnabled),
                                        .Source = New RemoteScheduleLocation(srcDeviceId, srcResId, srcPath),
                                        .AtHour = mins \ 60,
                                        .AtMinute = mins Mod 60,
                                        .IntervalMinutes = Math.Max(15, DraftInt(values, "interval", startInterval))
                                    }

                                    Dim opName As String = DraftText(values, "name", startName).Trim()
                                    If opName.Length > 0 Then payloadDef.Name = opName

                                    If Not String.Equals(chosenAction, "delete", StringComparison.Ordinal) Then
                                        Dim dstResId As String = DraftText(values, "dest-place", defaultDstRes).Trim()
                                        Dim dstPlace As RemoteSchedulePlace = FindPlace(placeList, dstResId)
                                        Dim dstDeviceId As String = If(dstPlace IsNot Nothing AndAlso Not String.IsNullOrEmpty(dstPlace.DeviceId),
                                                                       dstPlace.DeviceId, targetDevice.DeviceId)
                                        Dim dstPath As String = NormalizePath(DraftText(values, "dest-path", startDstPath))
                                        payloadDef.Destination = New RemoteScheduleLocation(dstDeviceId, dstResId, dstPath)
                                    End If

                                    If chosenAction = "copy" OrElse chosenAction = "move" OrElse chosenAction = "archive" Then
                                        payloadDef.Conflict = DraftText(values, "conflict", startConflict).Trim().ToLowerInvariant()
                                    End If
                                    If chosenAction = "archive" Then
                                        payloadDef.DeleteOriginalsAfterVerify = DraftBool(values, "verify-before-delete", startVerify)
                                    End If
                                    If chosenAction = "backup" Then
                                        payloadDef.KeepCount = Math.Max(1, Math.Min(999, DraftInt(values, "keep-count", startKeep)))
                                    End If

                                    If onSaveAsync Is Nothing Then Return DraftResult.Applied
                                    Dim opId As String = If(existing IsNot Nothing, existing.OperationId, String.Empty)
                                    Dim reply As RemoteScheduleReply = Await onSaveAsync.Invoke(opId, payloadDef, ct)
                                    If reply Is Nothing OrElse Not reply.Succeeded Then
                                        Return DraftResult.Refused(ScheduledRemoteText.DescribeReplyFailure(reply, payloadDef))
                                    End If
                                    Return DraftResult.Applied
                                End Function) With {
            .Draft = d,
            .Width = DialogWidth.Wide,
            .Flow = GroupFlow.OneColumn,
            .Resizable = True,
            .HelpSurface = "scheduled-manager",
            .SaveCaption = Localization.T("Сохранить"),
            .InitialFocus = "action"}
    End Function

    Friend Shared Function BuildHistoryDialog(targetDevice As ExchangeDeviceRecord,
                                              op As RemoteScheduleOperation,
                                              places As IReadOnlyList(Of RemoteSchedulePlace),
                                              runs As IReadOnlyList(Of RemoteScheduleHistoryRun)) As ReportDialog
        Dim targetLabel As String = DeviceLabel(targetDevice)
        Dim opTitle As String = ScheduledRemoteText.DescribeOperationTitle(op, places)
        Dim list As IReadOnlyList(Of RemoteScheduleHistoryRun) = If(runs, Array.Empty(Of RemoteScheduleHistoryRun)())
        Dim summary As String = If(list.Count = 0,
                                   Localization.T("Запуски отсутствуют."),
                                   Localization.TF("Записей истории на {0}: {1}", targetLabel, list.Count))
        Dim haltReason As String = ScheduledRemoteText.DescribeHaltReason(op?.State)
        If haltReason.Length > 0 Then
            summary = Localization.TF("{0} {1}", Localization.TF("Причина остановки: {0}.", haltReason), summary)
        End If
        Dim dlg As New ReportDialog("scheduled-remote-history",
                                    Localization.TF("{0}: {1}", Localization.T("История"), opTitle),
                                    summary) With {
            .Width = DialogWidth.Medium,
            .Severity = Tone.Info,
            .HelpSurface = "scheduled-manager"}
        If list.Count > 0 Then
            Dim lines As New List(Of ReportLine)(list.Count)
            For Each run As RemoteScheduleHistoryRun In list
                lines.Add(New ReportLine(ScheduledRemoteText.DescribeOutcome(run.Outcome), ScheduledRemoteText.DescribeHistoryRun(run)))
            Next
            dlg.Sections = New ReportSection() {
                New ReportSection(Localization.T("История"), lines.ToArray())}
        End If
        Return dlg
    End Function

    Friend Shared Function BuildDeleteQuestion(deviceName As String, operationName As String) As QuestionDialog
        Return New QuestionDialog("scheduled-remote-delete",
                                  Localization.T("Операция на другом устройстве"),
                                  Localization.TF("Удалить операцию «{0}» на устройстве «{1}»?", operationName, deviceName)) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer("delete", Localization.T("Удалить"), AnswerRole.Destructive)}}
    End Function

    Friend Shared Function BuildResultDialog(title As String, message As String, tone As Tone) As ReportDialog
        Return New ReportDialog("scheduled-remote-result",
                                If(String.IsNullOrEmpty(title), Localization.T("Расписание на другом устройстве"), title),
                                If(message, String.Empty)) With {
            .Width = DialogWidth.Medium,
            .Severity = tone,
            .HelpSurface = "scheduled-manager"}
    End Function

    Private Shared Function FindPlace(places As IReadOnlyList(Of RemoteSchedulePlace), resourceId As String) As RemoteSchedulePlace
        For Each p As RemoteSchedulePlace In places
            If String.Equals(p.ResourceId, resourceId, StringComparison.Ordinal) Then Return p
        Next
        Return Nothing
    End Function

    Private Shared Function NormalizePath(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return String.Empty
        Return raw.Replace("\"c, "/"c).Trim().Trim("/"c)
    End Function

    Private Shared Function DraftText(d As DraftValues, key As String, fallback As String) As String
        If d IsNot Nothing AndAlso d.IsChanged(key) Then Return If(d.Get(Of String)(key), String.Empty)
        Return If(fallback, String.Empty)
    End Function

    Private Shared Function DraftInt(d As DraftValues, key As String, fallback As Integer) As Integer
        If d IsNot Nothing AndAlso d.IsChanged(key) Then Return d.Get(Of Integer)(key)
        Return fallback
    End Function

    Private Shared Function DraftBool(d As DraftValues, key As String, fallback As Boolean) As Boolean
        If d IsNot Nothing AndAlso d.IsChanged(key) Then Return d.Get(Of Boolean)(key)
        Return fallback
    End Function

End Class
