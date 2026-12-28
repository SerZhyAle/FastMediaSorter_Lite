Option Strict On

Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class RowStringsFacts

    Private Shared ReadOnly Keys As String() = {
        "необязательно",
        "Изменить..",
        "Нажмите сочетание клавиш..",
        "задан",
        "Очистить",
        "Открыть в Проводнике",
        "Путь не найден",
        "Значение не распознано",
        "Отменить изменения",
        "Выключено",
        "Ошибка",
        "Ограничено"
    }

    Private Shared ReadOnly Members As String() = {
        "OptionalStep",
        "ChangeShortcut",
        "PressChord",
        "SecretSet",
        "Clear",
        "OpenInExplorer",
        "PathNotFound",
        "ValueNotUnderstood",
        "RevertDraft",
        "StateOff",
        "StateBroken",
        "StateRestricted"
    }

    Private Shared ReadOnly Folders As String() = {
        Path.Combine("src", "Localization"),
        Path.Combine("src", "FastMediaSorterCompanion", "Localization")
    }

    Private Shared Function ExtractAddCall(folderRel As String, key As String) As String
        Dim root As String = HostTypeFacts.FindRepoRoot()
        Dim dir As String = Path.Combine(root, folderRel)
        Dim needle As String = "Add(""" & key & ""","
        For Each f As String In Directory.GetFiles(dir, "*.vb", SearchOption.TopDirectoryOnly)
            Dim content As String = File.ReadAllText(f)
            Dim idx As Integer = content.IndexOf(needle, StringComparison.Ordinal)
            If idx >= 0 Then
                Dim depth As Integer = 0
                Dim inString As Boolean = False
                For i As Integer = idx To content.Length - 1
                    Dim ch As Char = content(i)
                    If ch = """"c Then
                        inString = Not inString
                    ElseIf Not inString Then
                        If ch = "("c Then
                            depth += 1
                        ElseIf ch = ")"c Then
                            depth -= 1
                            If depth = 0 Then
                                Return content.Substring(idx, i - idx + 1)
                            End If
                        End If
                    End If
                Next
            End If
        Next
        Return Nothing
    End Function

    Private Shared Function ExtractLiterals(callText As String) As List(Of String)
        Dim list As New List(Of String)()
        For Each m As Match In Regex.Matches(callText, """([^""]*)""")
            list.Add(m.Groups(1).Value)
        Next
        Return list
    End Function

    <Fact>
    Public Sub Each_row_string_exists_in_both_programs_with_thirteen_cells_and_no_smart_quotes()
        For Each folder As String In Folders
            For Each key As String In Keys
                Dim callText As String = ExtractAddCall(folder, key)
                Assert.False(String.IsNullOrEmpty(callText), $"Missing localization row for '{key}' in {folder}")
                Assert.False(callText.Contains(ChrW(&H201C)), $"Left smart quote in '{key}' ({folder})")
                Assert.False(callText.Contains(ChrW(&H201D)), $"Right smart quote in '{key}' ({folder})")
                Dim cells As List(Of String) = ExtractLiterals(callText)
                Assert.Equal(13, cells.Count)
                For Each cell As String In cells
                    Assert.False(String.IsNullOrWhiteSpace(cell), $"Empty cell in '{key}' ({folder})")
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub Interface_and_adapters_expose_the_twelve_row_strings()
        Dim sType As Type = GetType(IKitStrings)
        Dim viewerStrings As IKitStrings = New Global.fmsl.KitStrings()
        Dim managerStrings As IKitStrings = New Global.FastMediaSorterCompanion.KitStrings()
        For Each name As String In Members
            Dim prop As PropertyInfo = sType.GetProperty(name)
            Assert.NotNull(prop)
            Assert.False(String.IsNullOrEmpty(CStr(prop.GetValue(viewerStrings))), "Empty viewer string for " & name)
            Assert.False(String.IsNullOrEmpty(CStr(prop.GetValue(managerStrings))), "Empty manager string for " & name)
        Next
    End Sub

    <Fact>
    Public Sub KitStrings_implements_all_six_interfaces_and_tracks_live_language()
        Dim viewerObj As Object = New Global.fmsl.KitStrings()
        Dim managerObj As Object = New Global.FastMediaSorterCompanion.KitStrings()
        Dim ifaces As Type() = {
            GetType(IKitStrings),
            GetType(IKitRailStrings),
            GetType(IKitDetailsStrings),
            GetType(IKitKeyTesterStrings),
            GetType(IKitResetStrings),
            GetType(IKitTransferStrings)
        }
        For Each iface As Type In ifaces
            Assert.True(iface.IsInstanceOfType(viewerObj), "Viewer KitStrings missing " & iface.Name)
            Assert.True(iface.IsInstanceOfType(managerObj), "Manager KitStrings missing " & iface.Name)
        Next

        Dim prevViewer As String = Global.fmsl.Localization.CurrentCode
        Dim prevManager As String = Global.FastMediaSorterCompanion.Localization.CurrentCode
        Try
            For Each code As String In KitLanguages.Codes
                Global.fmsl.Localization.CurrentCode = code
                Global.FastMediaSorterCompanion.Localization.CurrentCode = code
                Dim expected As New KitDefaultStrings(code)
                For Each adapter As Object In {viewerObj, managerObj}
                    Dim s = DirectCast(adapter, IKitStrings)
                    Dim r = DirectCast(adapter, IKitRailStrings)
                    Dim d = DirectCast(adapter, IKitDetailsStrings)
                    Dim k = DirectCast(adapter, IKitKeyTesterStrings)
                    Dim rs = DirectCast(adapter, IKitResetStrings)
                    Dim t = DirectCast(adapter, IKitTransferStrings)
                    Assert.Equal(expected.Search, s.Search)
                    Assert.Equal(expected.Copy, s.Copy)
                    Assert.Equal(expected.StateOff, s.StateOff)
                    Assert.Equal(expected.NothingSelected, s.NothingSelected)
                    Assert.Equal(expected.Checking, s.Checking)
                    Assert.Equal(expected.OpensWindowTip("About"), s.OpensWindowTip("About"))
                    Assert.Equal(expected.SelectedCount(2, 5), s.SelectedCount(2, 5))
                    Assert.Equal(expected.SelectedItems(3), s.SelectedItems(3))
                    Assert.Equal(expected.StepOf(2, 4), s.StepOf(2, 4))
                    Assert.Equal(expected.SecretTooShort(8), s.SecretTooShort(8))
                    Assert.Equal(expected.ExpiresIn("5m"), s.ExpiresIn("5m"))
                    Assert.Equal(expected.RailResizeName, r.RailResizeName)
                    Assert.Equal(expected.DetailsResizeName, d.DetailsResizeName)
                    Assert.Equal(expected.TesterPrompt, k.TesterPrompt)
                    Assert.Equal(expected.TesterNothing("F9"), k.TesterNothing("F9"))
                    Assert.Equal(expected.TesterUnreadable, k.TesterUnreadable)
                    Assert.Equal(expected.ResetPage, rs.ResetPage)
                    Assert.Equal(expected.UndoReset, rs.UndoReset)
                    Assert.Equal(expected.ResetQuestion(1), rs.ResetQuestion(1))
                    Assert.Equal(expected.ResetQuestion(3), rs.ResetQuestion(3))
                    Assert.Equal(expected.ResetChange("A", "1", "2"), rs.ResetChange("A", "1", "2"))
                    Assert.Equal(expected.ResetNothing, rs.ResetNothing)
                    Assert.Equal(expected.ResetDone(1), rs.ResetDone(1))
                    Assert.Equal(expected.ResetDone(2), rs.ResetDone(2))
                    Assert.Equal(expected.UndoDone(1, 1), rs.UndoDone(1, 1))
                    Assert.Equal(expected.UndoDone(2, 2), rs.UndoDone(2, 2))
                    Assert.Equal(expected.UndoDone(1, 3), rs.UndoDone(1, 3))
                    Assert.Equal(expected.ValueOn, rs.ValueOn)
                    Assert.Equal(expected.ValueOff, rs.ValueOff)
                    Assert.Equal(expected.ValueEmpty, rs.ValueEmpty)
                    Assert.Equal(expected.ExportCaption, t.ExportCaption)
                    Assert.Equal(expected.ImportCaption, t.ImportCaption)
                    Assert.Equal(expected.UndoImportCaption, t.UndoImportCaption)
                    Assert.Equal(expected.ExportDone(1), t.ExportDone(1))
                    Assert.Equal(expected.ExportDone(2), t.ExportDone(2))
                    Assert.Equal(expected.Refused(SettingsDocumentFault.DuplicateKey, "k"), t.Refused(SettingsDocumentFault.DuplicateKey, "k"))
                    Assert.Equal(expected.SourceLine("App", "2026-12-27"), t.SourceLine("App", "2026-12-27"))
                    Assert.Equal(expected.PartCaption("P", 4), t.PartCaption("P", 4))
                    Assert.Equal(expected.ChangeLine("C", "a", "b"), t.ChangeLine("C", "a", "b"))
                    Assert.Equal(expected.ReplaceOnlyLine("C", "a", "b"), t.ReplaceOnlyLine("C", "a", "b"))
                    Assert.Equal(expected.SkipText(SkipReason.BadValue, "x"), t.SkipText(SkipReason.BadValue, "x"))
                    Assert.Equal(expected.ImportButton(1), t.ImportButton(1))
                    Assert.Equal(expected.ImportButton(2), t.ImportButton(2))
                    Assert.Equal(expected.ImportDone(1), t.ImportDone(1))
                    Assert.Equal(expected.ImportDone(2), t.ImportDone(2))
                    Assert.Equal(expected.UndoImportDone(1, 1), t.UndoImportDone(1, 1))
                    Assert.Equal(expected.UndoImportDone(2, 2), t.UndoImportDone(2, 2))
                    Assert.Equal(expected.UndoImportDone(1, 3), t.UndoImportDone(1, 3))
                Next
            Next
        Finally
            Global.fmsl.Localization.CurrentCode = prevViewer
            Global.FastMediaSorterCompanion.Localization.CurrentCode = prevManager
        End Try
    End Sub

    <Fact>
    Public Sub Viewer_KitStrings_matches_viewer_Localization_for_all_60_keys_across_13_languages()
        Dim adapter As New Global.fmsl.KitStrings()
        Dim prevViewer As String = Global.fmsl.Localization.CurrentCode
        Try
            For Each code As String In KitLanguages.Codes
                Global.fmsl.Localization.CurrentCode = code
                Dim checks As Tuple(Of String, String, String)() = {
                    Tuple.Create("Search", Global.fmsl.Localization.T("Поиск"), adapter.Search),
                    Tuple.Create("Help", Global.fmsl.Localization.T("Справка"), adapter.Help),
                    Tuple.Create("More", Global.fmsl.Localization.T("Ещё"), adapter.More),
                    Tuple.Create("Loading", Global.fmsl.Localization.T("Загрузка.."), adapter.Loading),
                    Tuple.Create("Close", Global.fmsl.Localization.T("Закрыть"), adapter.Close),
                    Tuple.Create("Cancel", Global.fmsl.Localization.T("Отмена"), adapter.Cancel),
                    Tuple.Create("Ok", Global.fmsl.Localization.T("ОК"), adapter.Ok),
                    Tuple.Create("Apply", Global.fmsl.Localization.T("Применить"), adapter.Apply),
                    Tuple.Create("Retry", Global.fmsl.Localization.T("Повторить"), adapter.Retry),
                    Tuple.Create("Reset", Global.fmsl.Localization.T("Сбросить"), adapter.Reset),
                    Tuple.Create("ExpandAll", Global.fmsl.Localization.T("Развернуть все"), adapter.ExpandAll),
                    Tuple.Create("CollapseAll", Global.fmsl.Localization.T("Свернуть все"), adapter.CollapseAll),
                    Tuple.Create("Browse", Global.fmsl.Localization.T("Обзор.."), adapter.Browse),
                    Tuple.Create("Copy", Global.fmsl.Localization.T("Копировать"), adapter.Copy),
                    Tuple.Create("Columns", Global.fmsl.Localization.T("Столбцы.."), adapter.Columns),
                    Tuple.Create("NothingFound", Global.fmsl.Localization.T("Ничего не найдено"), adapter.NothingFound),
                    Tuple.Create("OpensWindow", Global.fmsl.Localization.T("открывает окно"), adapter.OpensWindow),
                    Tuple.Create("Pending", Global.fmsl.Localization.T("Не применено"), adapter.Pending),
                    Tuple.Create("CommandFailed", Global.fmsl.Localization.T("Не удалось выполнить действие."), adapter.CommandFailed),
                    Tuple.Create("PageHelpTip", Global.fmsl.Localization.T("Справка по странице (F1)"), adapter.PageHelpTip),
                    Tuple.Create("SearchPrompt", Global.fmsl.Localization.T("Поиск (Ctrl+F)"), adapter.SearchPrompt),
                    Tuple.Create("ClearSearch", Global.fmsl.Localization.T("Очистить поиск"), adapter.ClearSearch),
                    Tuple.Create("NavigationName", Global.fmsl.Localization.T("Разделы"), adapter.NavigationName),
                    Tuple.Create("RailResizeName", Global.fmsl.Localization.T("Ширина списка разделов"), adapter.RailResizeName),
                    Tuple.Create("OpensWindowTip", Global.fmsl.Localization.TF("Открывает окно «{0}»", "About"), adapter.OpensWindowTip("About")),
                    Tuple.Create("OptionalStep", Global.fmsl.Localization.T("необязательно"), adapter.OptionalStep),
                    Tuple.Create("ChangeShortcut", Global.fmsl.Localization.T("Изменить.."), adapter.ChangeShortcut),
                    Tuple.Create("PressChord", Global.fmsl.Localization.T("Нажмите сочетание клавиш.."), adapter.PressChord),
                    Tuple.Create("SecretSet", Global.fmsl.Localization.T("задан"), adapter.SecretSet),
                    Tuple.Create("Clear", Global.fmsl.Localization.T("Очистить"), adapter.Clear),
                    Tuple.Create("OpenInExplorer", Global.fmsl.Localization.T("Открыть в Проводнике"), adapter.OpenInExplorer),
                    Tuple.Create("PathNotFound", Global.fmsl.Localization.T("Путь не найден"), adapter.PathNotFound),
                    Tuple.Create("ValueNotUnderstood", Global.fmsl.Localization.T("Значение не распознано"), adapter.ValueNotUnderstood),
                    Tuple.Create("RevertDraft", Global.fmsl.Localization.T("Отменить изменения"), adapter.RevertDraft),
                    Tuple.Create("StateOff", Global.fmsl.Localization.T("Выключено"), adapter.StateOff),
                    Tuple.Create("StateBroken", Global.fmsl.Localization.T("Ошибка"), adapter.StateBroken),
                    Tuple.Create("StateRestricted", Global.fmsl.Localization.T("Ограничено"), adapter.StateRestricted),
                    Tuple.Create("Refresh", Global.fmsl.Localization.T("Обновить"), adapter.Refresh),
                    Tuple.Create("Filter", Global.fmsl.Localization.T("Фильтр"), adapter.Filter),
                    Tuple.Create("SelectedCount", Global.fmsl.Localization.TF("Выбрано {0} из {1}", 2, 5), adapter.SelectedCount(2, 5)),
                    Tuple.Create("NothingSelected", Global.fmsl.Localization.T("Ничего не выбрано"), adapter.NothingSelected),
                    Tuple.Create("SelectedItems", Global.fmsl.Localization.TF("Выбрано элементов: {0}", 4), adapter.SelectedItems(4)),
                    Tuple.Create("LoadFailed", Global.fmsl.Localization.T("Не удалось загрузить список."), adapter.LoadFailed),
                    Tuple.Create("DetailsPane", Global.fmsl.Localization.T("Сведения"), adapter.DetailsPane),
                    Tuple.Create("ViewDetails", Global.fmsl.Localization.T("Таблица"), adapter.ViewDetails),
                    Tuple.Create("ViewCompact", Global.fmsl.Localization.T("Список"), adapter.ViewCompact),
                    Tuple.Create("ViewTiles", Global.fmsl.Localization.T("Плитка"), adapter.ViewTiles),
                    Tuple.Create("Save", Global.fmsl.Localization.T("Сохранить"), adapter.Save),
                    Tuple.Create("Back", Global.fmsl.Localization.T("Назад"), adapter.Back),
                    Tuple.Create("Next", Global.fmsl.Localization.T("Далее"), adapter.[Next]),
                    Tuple.Create("Finish", Global.fmsl.Localization.T("Готово"), adapter.Finish),
                    Tuple.Create("Skip", Global.fmsl.Localization.T("Пропустить"), adapter.Skip),
                    Tuple.Create("StepOf", Global.fmsl.Localization.TF("Шаг {0} из {1}", 2, 6), adapter.StepOf(2, 6)),
                    Tuple.Create("SaveToFile", Global.fmsl.Localization.T("Сохранить в файл.."), adapter.SaveToFile),
                    Tuple.Create("Checking", Global.fmsl.Localization.T("Проверка.."), adapter.Checking),
                    Tuple.Create("SecretRepeat", Global.fmsl.Localization.T("Повторите ввод"), adapter.SecretRepeat),
                    Tuple.Create("SecretMismatch", Global.fmsl.Localization.T("Значения не совпадают."), adapter.SecretMismatch),
                    Tuple.Create("SecretTooShort", Global.fmsl.Localization.TF("Минимальная длина: {0}.", 8), adapter.SecretTooShort(8)),
                    Tuple.Create("ExpiresIn", Global.fmsl.Localization.TF("Действует ещё {0}", "5m"), adapter.ExpiresIn("5m")),
                    Tuple.Create("Copied", Global.fmsl.Localization.T("Скопировано"), adapter.Copied)
                }
                Assert.Equal(60, checks.Length)
                For Each row In checks
                    Assert.True(String.Equals(row.Item2, row.Item3, StringComparison.Ordinal),
                                $"Mismatch for {row.Item1} [{code}]: viewer='{row.Item2}' kit='{row.Item3}'")
                Next
            Next
        Finally
            Global.fmsl.Localization.CurrentCode = prevViewer
        End Try
    End Sub

    <Fact>
    Public Sub Host_OpenAsset_skips_embedded_glyphs_and_preserves_exchange_mark_and_non_glyph_assets()
        Dim viewerHost As IKitHost = New Global.fmsl.ViewerKitHost()
        Dim managerHost As IKitHost = New Global.FastMediaSorterCompanion.ManagerKitHost()
        Assert.True(KitGlyphPack.Default.Contains("app.help"))
        Assert.True(KitGlyphPack.Default.Contains("nav.menu"))

        For Each host As IKitHost In {viewerHost, managerHost}
            Assert.Null(host.OpenAsset("glyphs/app.help.svg"))
            Assert.Null(host.OpenAsset("glyphs/nav.menu.svg"))
            Assert.Null(host.OpenAsset("glyphs/nonexistent-custom.svg"))
            Using mark As Stream = host.OpenAsset("glyphs/exchange-mark.svg")
                Assert.NotNull(mark)
                Assert.True(mark.Length > 0)
            End Using
            Using guide As Stream = host.OpenAsset("help/port-forward.html")
                Assert.NotNull(guide)
                Assert.True(guide.Length > 0)
            End Using
            Dim catalog As New GlyphCatalog(host)
            Dim geo As Geometry = catalog.Find("app.help")
            Assert.NotNull(geo)
            Assert.False(geo.IsEmpty())
            Assert.True(geo.IsFrozen)
        Next

        Using flag As Stream = viewerHost.OpenAsset("flags/en.png")
            Assert.NotNull(flag)
            Assert.True(flag.Length > 0)
        End Using
        Using lic As Stream = managerHost.OpenAsset("LICENSE")
            Assert.NotNull(lic)
            Assert.True(lic.Length > 0)
        End Using
    End Sub

End Class
