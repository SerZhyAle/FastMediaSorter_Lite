Option Strict On

Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports Sza.UiKit.Host
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ShellStringsFacts

    Private Shared ReadOnly Keys As String() = {
        "Справка по странице (F1)",
        "Поиск (Ctrl+F)",
        "Очистить поиск",
        "Открывает окно «{0}»",
        "Разделы",
        "Ширина списка разделов"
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
                Dim endIdx As Integer = content.IndexOf(")"c, idx)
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
                                endIdx = i
                                Exit For
                            End If
                        End If
                    End If
                Next
                If endIdx > idx Then
                    Return content.Substring(idx, endIdx - idx + 1)
                End If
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
    Public Sub EachKey_HasARow_InBothPrograms()
        For Each folder As String In Folders
            For Each key As String In Keys
                Dim callText As String = ExtractAddCall(folder, key)
                Assert.False(String.IsNullOrEmpty(callText), $"Missing localization row for '{key}' in {folder}")
            Next
        Next
    End Sub

    <Fact>
    Public Sub EachRow_HasThirteenCells()
        For Each folder As String In Folders
            For Each key As String In Keys
                Dim callText As String = ExtractAddCall(folder, key)
                Assert.NotNull(callText)
                Dim cells As List(Of String) = ExtractLiterals(callText)
                Assert.Equal(13, cells.Count)
                For Each cell As String In cells
                    Assert.False(String.IsNullOrWhiteSpace(cell), $"Empty cell in '{key}' ({folder})")
                Next
            Next
        Next
    End Sub

    <Fact>
    Public Sub NoSmartQuote_InTheRows()
        For Each folder As String In Folders
            For Each key As String In Keys
                Dim callText As String = ExtractAddCall(folder, key)
                Assert.NotNull(callText)
                Assert.False(callText.Contains(ChrW(&H201C)), $"Left smart quote in '{key}' ({folder})")
                Assert.False(callText.Contains(ChrW(&H201D)), $"Right smart quote in '{key}' ({folder})")
            Next
        Next
    End Sub

    <Fact>
    Public Sub OpensWindowTip_KeepsThePlaceholder()
        For Each folder As String In Folders
            Dim callText As String = ExtractAddCall(folder, "Открывает окно «{0}»")
            Assert.NotNull(callText)
            Dim cells As List(Of String) = ExtractLiterals(callText)
            Assert.Equal(13, cells.Count)
            For Each cell As String In cells
                Dim first As Integer = cell.IndexOf("{0}", StringComparison.Ordinal)
                Dim last As Integer = cell.LastIndexOf("{0}", StringComparison.Ordinal)
                Assert.True(first >= 0 AndAlso first = last, $"Cell must hold {{0}} once: '{cell}' ({folder})")
            Next
        Next
    End Sub

    <Fact>
    Public Sub Interface_HasTheFiveMembers()
        Dim sType As Type = GetType(IKitStrings)
        Assert.NotNull(sType.GetProperty("PageHelpTip"))
        Assert.NotNull(sType.GetProperty("SearchPrompt"))
        Assert.NotNull(sType.GetProperty("ClearSearch"))
        Assert.NotNull(sType.GetProperty("NavigationName"))
        Dim tipMethod As MethodInfo = sType.GetMethod("OpensWindowTip", New Type() {GetType(String)})
        Assert.NotNull(tipMethod)

        Dim hType As Type = GetType(IKitHost)
        Dim inkMethod As MethodInfo = hType.GetMethod("IdentityInk", New Type() {GetType(String)})
        Assert.NotNull(inkMethod)

        Dim rType As Type = GetType(IKitRailStrings)
        Assert.NotNull(rType.GetProperty("RailResizeName"))
    End Sub

End Class
