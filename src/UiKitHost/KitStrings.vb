#If Not NETFRAMEWORK Then
Option Strict On

Friend NotInheritable Class KitStrings
    Implements Sza.UiKit.Host.IKitStrings
    Implements Sza.UiKit.Host.IKitRailStrings

    Public ReadOnly Property Search As String Implements Sza.UiKit.Host.IKitStrings.Search
        Get
            Return Localization.T("Поиск")
        End Get
    End Property

    Public ReadOnly Property Help As String Implements Sza.UiKit.Host.IKitStrings.Help
        Get
            Return Localization.T("Справка")
        End Get
    End Property

    Public ReadOnly Property More As String Implements Sza.UiKit.Host.IKitStrings.More
        Get
            Return Localization.T("Ещё")
        End Get
    End Property

    Public ReadOnly Property Loading As String Implements Sza.UiKit.Host.IKitStrings.Loading
        Get
            Return Localization.T("Загрузка..")
        End Get
    End Property

    Public ReadOnly Property Close As String Implements Sza.UiKit.Host.IKitStrings.Close
        Get
            Return Localization.T("Закрыть")
        End Get
    End Property

    Public ReadOnly Property Cancel As String Implements Sza.UiKit.Host.IKitStrings.Cancel
        Get
            Return Localization.T("Отмена")
        End Get
    End Property

    Public ReadOnly Property Ok As String Implements Sza.UiKit.Host.IKitStrings.Ok
        Get
            Return Localization.T("ОК")
        End Get
    End Property

    Public ReadOnly Property Apply As String Implements Sza.UiKit.Host.IKitStrings.Apply
        Get
            Return Localization.T("Применить")
        End Get
    End Property

    Public ReadOnly Property Retry As String Implements Sza.UiKit.Host.IKitStrings.Retry
        Get
            Return Localization.T("Повторить")
        End Get
    End Property

    Public ReadOnly Property Reset As String Implements Sza.UiKit.Host.IKitStrings.Reset
        Get
            Return Localization.T("Сбросить")
        End Get
    End Property

    Public ReadOnly Property ExpandAll As String Implements Sza.UiKit.Host.IKitStrings.ExpandAll
        Get
            Return Localization.T("Развернуть все")
        End Get
    End Property

    Public ReadOnly Property CollapseAll As String Implements Sza.UiKit.Host.IKitStrings.CollapseAll
        Get
            Return Localization.T("Свернуть все")
        End Get
    End Property

    Public ReadOnly Property Browse As String Implements Sza.UiKit.Host.IKitStrings.Browse
        Get
            Return Localization.T("Обзор..")
        End Get
    End Property

    Public ReadOnly Property Copy As String Implements Sza.UiKit.Host.IKitStrings.Copy
        Get
            Return Localization.T("Копировать")
        End Get
    End Property

    Public ReadOnly Property Columns As String Implements Sza.UiKit.Host.IKitStrings.Columns
        Get
            Return Localization.T("Столбцы..")
        End Get
    End Property

    Public ReadOnly Property NothingFound As String Implements Sza.UiKit.Host.IKitStrings.NothingFound
        Get
            Return Localization.T("Ничего не найдено")
        End Get
    End Property

    Public ReadOnly Property OpensWindow As String Implements Sza.UiKit.Host.IKitStrings.OpensWindow
        Get
            Return Localization.T("открывает окно")
        End Get
    End Property

    Public ReadOnly Property Pending As String Implements Sza.UiKit.Host.IKitStrings.Pending
        Get
            Return Localization.T("Не применено")
        End Get
    End Property

    Public ReadOnly Property CommandFailed As String Implements Sza.UiKit.Host.IKitStrings.CommandFailed
        Get
            Return Localization.T("Не удалось выполнить действие.")
        End Get
    End Property

    Public ReadOnly Property PageHelpTip As String Implements Sza.UiKit.Host.IKitStrings.PageHelpTip
        Get
            Return Localization.T("Справка по странице (F1)")
        End Get
    End Property

    Public ReadOnly Property SearchPrompt As String Implements Sza.UiKit.Host.IKitStrings.SearchPrompt
        Get
            Return Localization.T("Поиск (Ctrl+F)")
        End Get
    End Property

    Public ReadOnly Property ClearSearch As String Implements Sza.UiKit.Host.IKitStrings.ClearSearch
        Get
            Return Localization.T("Очистить поиск")
        End Get
    End Property

    Public ReadOnly Property NavigationName As String Implements Sza.UiKit.Host.IKitStrings.NavigationName
        Get
            Return Localization.T("Разделы")
        End Get
    End Property

    Public ReadOnly Property RailResizeName As String Implements Sza.UiKit.Host.IKitRailStrings.RailResizeName
        Get
            Return Localization.T("Ширина списка разделов")
        End Get
    End Property

    Public Function OpensWindowTip(windowTitle As String) As String Implements Sza.UiKit.Host.IKitStrings.OpensWindowTip
        Return Localization.TF("Открывает окно «{0}»", windowTitle)
    End Function

    Public ReadOnly Property OptionalStep As String Implements Sza.UiKit.Host.IKitStrings.OptionalStep
        Get
            Return Localization.T("необязательно")
        End Get
    End Property

    Public ReadOnly Property ChangeShortcut As String Implements Sza.UiKit.Host.IKitStrings.ChangeShortcut
        Get
            Return Localization.T("Изменить..")
        End Get
    End Property

    Public ReadOnly Property PressChord As String Implements Sza.UiKit.Host.IKitStrings.PressChord
        Get
            Return Localization.T("Нажмите сочетание клавиш..")
        End Get
    End Property

    Public ReadOnly Property SecretSet As String Implements Sza.UiKit.Host.IKitStrings.SecretSet
        Get
            Return Localization.T("задан")
        End Get
    End Property

    Public ReadOnly Property Clear As String Implements Sza.UiKit.Host.IKitStrings.Clear
        Get
            Return Localization.T("Очистить")
        End Get
    End Property

    Public ReadOnly Property OpenInExplorer As String Implements Sza.UiKit.Host.IKitStrings.OpenInExplorer
        Get
            Return Localization.T("Открыть в Проводнике")
        End Get
    End Property

    Public ReadOnly Property PathNotFound As String Implements Sza.UiKit.Host.IKitStrings.PathNotFound
        Get
            Return Localization.T("Путь не найден")
        End Get
    End Property

    Public ReadOnly Property ValueNotUnderstood As String Implements Sza.UiKit.Host.IKitStrings.ValueNotUnderstood
        Get
            Return Localization.T("Значение не распознано")
        End Get
    End Property

    Public ReadOnly Property RevertDraft As String Implements Sza.UiKit.Host.IKitStrings.RevertDraft
        Get
            Return Localization.T("Отменить изменения")
        End Get
    End Property

    Public ReadOnly Property StateOff As String Implements Sza.UiKit.Host.IKitStrings.StateOff
        Get
            Return Localization.T("Выключено")
        End Get
    End Property

    Public ReadOnly Property StateBroken As String Implements Sza.UiKit.Host.IKitStrings.StateBroken
        Get
            Return Localization.T("Ошибка")
        End Get
    End Property

    Public ReadOnly Property StateRestricted As String Implements Sza.UiKit.Host.IKitStrings.StateRestricted
        Get
            Return Localization.T("Ограничено")
        End Get
    End Property

    Public ReadOnly Property Refresh As String Implements Sza.UiKit.Host.IKitStrings.Refresh
        Get
            Return Localization.T("Обновить")
        End Get
    End Property

    Public ReadOnly Property Filter As String Implements Sza.UiKit.Host.IKitStrings.Filter
        Get
            Return Localization.T("Фильтр")
        End Get
    End Property

    Public Function SelectedCount(selected As Integer, total As Integer) As String Implements Sza.UiKit.Host.IKitStrings.SelectedCount
        Return Localization.TF("Выбрано {0} из {1}", selected, total)
    End Function

    Public ReadOnly Property NothingSelected As String Implements Sza.UiKit.Host.IKitStrings.NothingSelected
        Get
            Return Localization.T("Ничего не выбрано")
        End Get
    End Property

    Public Function SelectedItems(count As Integer) As String Implements Sza.UiKit.Host.IKitStrings.SelectedItems
        Return Localization.TF("Выбрано элементов: {0}", count)
    End Function

    Public ReadOnly Property LoadFailed As String Implements Sza.UiKit.Host.IKitStrings.LoadFailed
        Get
            Return Localization.T("Не удалось загрузить список.")
        End Get
    End Property

    Public ReadOnly Property DetailsPane As String Implements Sza.UiKit.Host.IKitStrings.DetailsPane
        Get
            Return Localization.T("Сведения")
        End Get
    End Property

    Public ReadOnly Property ViewDetails As String Implements Sza.UiKit.Host.IKitStrings.ViewDetails
        Get
            Return Localization.T("Таблица")
        End Get
    End Property

    Public ReadOnly Property ViewCompact As String Implements Sza.UiKit.Host.IKitStrings.ViewCompact
        Get
            Return Localization.T("Список")
        End Get
    End Property

    Public ReadOnly Property ViewTiles As String Implements Sza.UiKit.Host.IKitStrings.ViewTiles
        Get
            Return Localization.T("Плитка")
        End Get
    End Property

    Public ReadOnly Property Save As String Implements Sza.UiKit.Host.IKitStrings.Save
        Get
            Return Localization.T("Сохранить")
        End Get
    End Property

    Public ReadOnly Property Back As String Implements Sza.UiKit.Host.IKitStrings.Back
        Get
            Return Localization.T("Назад")
        End Get
    End Property

    Public ReadOnly Property [Next] As String Implements Sza.UiKit.Host.IKitStrings.[Next]
        Get
            Return Localization.T("Далее")
        End Get
    End Property

    Public ReadOnly Property Finish As String Implements Sza.UiKit.Host.IKitStrings.Finish
        Get
            Return Localization.T("Готово")
        End Get
    End Property

    Public ReadOnly Property Skip As String Implements Sza.UiKit.Host.IKitStrings.Skip
        Get
            Return Localization.T("Пропустить")
        End Get
    End Property

    Public Function StepOf(index As Integer, count As Integer) As String Implements Sza.UiKit.Host.IKitStrings.StepOf
        Return Localization.TF("Шаг {0} из {1}", index, count)
    End Function

    Public ReadOnly Property SaveToFile As String Implements Sza.UiKit.Host.IKitStrings.SaveToFile
        Get
            Return Localization.T("Сохранить в файл..")
        End Get
    End Property

    Public ReadOnly Property Checking As String Implements Sza.UiKit.Host.IKitStrings.Checking
        Get
            Return Localization.T("Проверка..")
        End Get
    End Property

    Public ReadOnly Property SecretRepeat As String Implements Sza.UiKit.Host.IKitStrings.SecretRepeat
        Get
            Return Localization.T("Повторите ввод")
        End Get
    End Property

    Public ReadOnly Property SecretMismatch As String Implements Sza.UiKit.Host.IKitStrings.SecretMismatch
        Get
            Return Localization.T("Значения не совпадают.")
        End Get
    End Property

    Public Function SecretTooShort(minLength As Integer) As String Implements Sza.UiKit.Host.IKitStrings.SecretTooShort
        Return Localization.TF("Минимальная длина: {0}.", minLength)
    End Function

    Public Function ExpiresIn(remaining As String) As String Implements Sza.UiKit.Host.IKitStrings.ExpiresIn
        Return Localization.TF("Действует ещё {0}", remaining)
    End Function

    Public ReadOnly Property Copied As String Implements Sza.UiKit.Host.IKitStrings.Copied
        Get
            Return Localization.T("Скопировано")
        End Get
    End Property

End Class
#End If
