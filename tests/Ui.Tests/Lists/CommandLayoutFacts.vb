Imports System.Threading.Tasks
Imports System.Windows.Input
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class CommandLayoutFacts
    <Fact>
    Public Sub CommandPlacementsUseOneDeclarationAndFilterUnavailableParts()
        Dim commands = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)()).Commands.
            Append(New KitCommand("missing", "Missing", Function(context) Task.CompletedTask) With {
                       .Part = "uninstalled", .Place = CommandPlace.Bar Or CommandPlace.More Or CommandPlace.RowMenu
                   }).ToArray()
        Dim installed As Func(Of String, Boolean) = Function(id) False

        Assert.Equal({"create", "edit", "run", "delete"}, CommandLayout.Bar(commands, installed).Select(Function(item) item.Id))
        Assert.Equal({"export"}, CommandLayout.More(commands, installed).Select(Function(item) item.Id))
        Assert.Equal({"edit", "run", "delete"}, CommandLayout.RowMenu(commands, "edit", installed).Select(Function(item) item.Id))
    End Sub

    <Theory>
    <InlineData(300, 0)>
    <InlineData(170, 2)>
    <InlineData(30, 3)>
    Public Sub OverflowMovesWholeButtonsAndKeepsThePrimary(available As Double, expected As Integer)
        Dim actual = CommandLayout.OverflowCount({60.0, 50.0, 50.0, 50.0}, {0.0, 8.0, 2.0, 16.0},
                                                 50.0, available, True)
        Assert.Equal(expected, actual)
    End Sub

    <Fact>
    Public Sub ShortcutMatchesTheCompleteChord()
        Dim commands = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)()).Commands

        Assert.Equal("create", CommandLayout.ByShortcut(commands, Key.N, ModifierKeys.Control).Id)
        Assert.Equal("delete", CommandLayout.ByShortcut(commands, Key.Delete, ModifierKeys.None).Id)
        Assert.Null(CommandLayout.ByShortcut(commands, Key.N, ModifierKeys.Control Or ModifierKeys.Shift))
    End Sub
End Class
