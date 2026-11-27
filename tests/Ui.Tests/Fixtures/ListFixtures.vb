Imports System.Threading.Tasks
Imports Fms.UiKit.Model

Friend NotInheritable Class FixtureOperation
    Friend Id As String
    Friend Name As String
    Friend Action As String
    Friend Source As String
    Friend NextRun As DateTime?
    Friend LastResult As String
    Friend Enabled As Boolean
    Friend Failed As Boolean
End Class

Friend NotInheritable Class ListFixtures
    Private Sub New()
    End Sub

    ''' <summary>count rows; row i is disabled when i Mod 7 = 3 and failed when i Mod 11 = 5.</summary>
    Friend Shared Function Rows(count As Integer) As List(Of FixtureOperation)
        Dim result As New List(Of FixtureOperation)(count)
        For i = 0 To count - 1
            result.Add(New FixtureOperation With {
                .Id = "op" & i.ToString("D5"),
                .Name = "Копирование фото " & (i + 1).ToString(),
                .Action = If(i Mod 2 = 0, "Копировать", "Переместить"),
                .Source = "D:\Фото\Архив\2026\Папка с длинным названием " & (i + 1).ToString(),
                .NextRun = If(i Mod 7 = 3, CType(Nothing, DateTime?), New DateTime(2026, 11, 26, 3, 0, 0).AddHours(i)),
                .LastResult = If(i Mod 11 = 5, "Ошибка: нет доступа к папке", "Готово"),
                .Enabled = (i Mod 7 <> 3),
                .Failed = (i Mod 11 = 5)})
        Next
        Return result
    End Function

    ''' <summary>The fixture list. data is read on every Load, so a fact changes it and calls RefreshAsync.</summary>
    Friend Shared Function Operations(data As List(Of FixtureOperation),
                                      ran As List(Of String)) As ListSpec(Of FixtureOperation)
        Dim list As New ListSpec(Of FixtureOperation)(
            "fixture-operations",
            Function(row) row.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of FixtureOperation))(data.ToArray()))

        list.Columns = {
            New ListColumn(Of FixtureOperation)("name", "Название", Function(row) row.Name) With {
                .Required = True, .MinWidth = 140, .Weight = 2,
                .Secondary = Function(row) row.Action},
            New ListColumn(Of FixtureOperation)("source", "Источник", Function(row) row.Source) With {
                .MinWidth = 120, .Weight = 3, .Priority = 2, .Trim = ColumnTrim.Middle, .LtrValue = True},
            New ListColumn(Of FixtureOperation)("next", "Следующий запуск",
                    Function(row) If(row.NextRun.HasValue, row.NextRun.Value.ToString("g"), "Не назначен")) With {
                .MinWidth = 110, .Weight = 0, .Priority = 1, .Align = ColumnAlign.End,
                .SortKey = Function(row) If(row.NextRun.HasValue, CType(row.NextRun.Value, IComparable), Nothing)},
            New ListColumn(Of FixtureOperation)("result", "Последний результат", Function(row) row.LastResult) With {
                .MinWidth = 100, .Weight = 1, .Priority = 3,
                .Tone = Function(row) If(row.Failed, Tone.Danger, Tone.Neutral)},
            New ListColumn(Of FixtureOperation)("id", "Идентификатор", Function(row) row.Id) With {
                .DefaultVisible = False, .MinWidth = 80, .Weight = 0, .Priority = 4, .LtrValue = True}}

        list.Checked = Function(row) row.Enabled
        list.SetChecked = Sub(row, value) row.Enabled = value
        list.CheckCaption = "Включена"
        list.RowTone = Function(row) If(row.Enabled, Tone.Neutral, Tone.Warning)
        list.Same = Function(a, b) a.Name = b.Name AndAlso a.Enabled = b.Enabled AndAlso a.LastResult = b.LastResult
        list.MultiSelect = True
        list.Filter = True
        list.DefaultSort = "name"
        list.DetailsPlace = DetailsPlace.Below
        list.DefaultCommand = "edit"
        list.Empty = Function() New EmptyState("Операций пока нет.") With {
            .Detail = "Создайте первую операцию - она появится в этом списке.",
            .Command = list.Commands(0)}

        list.Commands = {
            New KitCommand("create", "Создать..", Function(context)
                                                    ran.Add("create")
                                                    Return Task.CompletedTask
                                                End Function) With {
                .Rank = CommandRank.Primary, .Glyph = "action.add", .Shortcut = "Ctrl+N"},
            New KitCommand("edit", "Изменить..", Function(context)
                                                   ran.Add("edit:" & context.SelectedKeys(0))
                                                   Return Task.CompletedTask
                                               End Function) With {
                .NeedsSelection = True, .SingleSelection = True, .Glyph = "action.edit",
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .DisabledReason = Function(context) "Выберите одну операцию."},
            New KitCommand("run", "Выполнить сейчас", Function(context)
                                                         ran.Add("run:" & String.Join(",", context.SelectedKeys))
                                                         Return Task.CompletedTask
                                                     End Function) With {
                .NeedsSelection = True, .Glyph = "action.run",
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
            New KitCommand("export", "Экспорт списка..", Function(context)
                                                           ran.Add("export")
                                                           Return Task.CompletedTask
                                                       End Function) With {.Place = CommandPlace.More},
            New KitCommand("delete", "Удалить", Function(context)
                                                  ran.Add("delete:" & String.Join(",", context.SelectedKeys))
                                                  Return Task.CompletedTask
                                              End Function) With {
                .Rank = CommandRank.Destructive, .NeedsSelection = True, .Glyph = "action.delete",
                .Shortcut = "Delete", .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .Confirm = Function(context) New QuestionDialog(
                    "fixture-delete", "Удаление операции", "Удалить выбранные операции?") With {
                    .Severity = Tone.Warning,
                    .Details = Function() context.SelectedKeys,
                    .Answers = {New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel) With {.IsDefault = True},
                                New DialogAnswer("delete", "Удалить", AnswerRole.Destructive)}}}}

        list.Details = Function(row) {
            New SettingGroup("fixture-details", "Сведения") With {
                .Rows = {New InfoSetting("d-source", "Источник") With {.Value = Function() row.Source},
                         New InfoSetting("d-result", "Последний результат") With {.Value = Function() row.LastResult}}}}
        Return list
    End Function

    Friend Shared Function Grouped(data As List(Of FixtureOperation),
                                   ran As List(Of String)) As ListSpec(Of FixtureOperation)
        Dim list = Operations(data, ran)
        list.GroupKey = Function(row) row.Action
        list.GroupCaption = Function(key) key
        list.Facets = {
            New ListFacet(Of FixtureOperation)(
                "state",
                "Состояние",
                Function() {
                    New ChoiceItem("", "Все"),
                    New ChoiceItem("on", "Включённые"),
                    New ChoiceItem("off", "Выключенные")
                },
                Function(row, choiceId)
                    If String.Equals(choiceId, "on", StringComparison.Ordinal) Then Return row.Enabled
                    If String.Equals(choiceId, "off", StringComparison.Ordinal) Then Return Not row.Enabled
                    Return True
                End Function)
        }
        Return list
    End Function

    Friend Shared Function Editable(data As List(Of FixtureOperation),
                                    ran As List(Of String)) As ListSpec(Of FixtureOperation)
        Dim list = Operations(data, ran)
        Dim nameCol = list.Columns.First(Function(c) c.Id = "name")
        nameCol.Editor = New TextCellEditor(Of FixtureOperation) With {
            .Initial = Function(r) r.Name,
            .Check = Function(r, text) If(String.IsNullOrWhiteSpace(text), "Введите название.", Nothing),
            .Commit = Function(r, text)
                          r.Name = text
                          ran.Add("rename:" & r.Id & ":" & text)
                          Return Task.FromResult(Of String)(Nothing)
                      End Function
        }
        Dim idCol = list.Columns.First(Function(c) c.Id = "id")
        idCol.DefaultVisible = True
        idCol.Required = True
        idCol.Editor = New ShortcutCellEditor(Of FixtureOperation) With {
            .Format = Function(chord)
                          Dim parts As New List(Of String)()
                          If chord.Control Then parts.Add("Ctrl")
                          If chord.Shift Then parts.Add("Shift")
                          If chord.Alt Then parts.Add("Alt")
                          If chord.VirtualKey > 0 Then parts.Add(ChrW(chord.VirtualKey).ToString())
                          Return String.Join("+", parts)
                      End Function,
            .Commit = Function(r, text)
                          r.LastResult = text
                          ran.Add("shortcut:" & r.Id & ":" & text)
                          Return Task.FromResult(Of String)(Nothing)
                      End Function
        }
        Return list
    End Function
End Class
