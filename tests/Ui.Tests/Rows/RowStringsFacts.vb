Option Strict On

Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports Fms.UiKit.Host
Imports Xunit

<Trait("Kind", "UiKit")>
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

End Class
