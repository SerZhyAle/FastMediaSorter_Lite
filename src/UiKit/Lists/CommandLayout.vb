Imports System.Windows.Input
Imports Fms.UiKit.Model

Namespace Lists
    Friend Structure CommandSlot
        Friend Width As Double
        Friend Gap As Double
    End Structure

    Friend NotInheritable Class CommandLayout
        Private Sub New()
        End Sub

        Friend Shared Function Bar(commands As KitCommand(), hasPart As Func(Of String, Boolean)) As List(Of KitCommand)
            Return Placed(commands, CommandPlace.Bar, hasPart).
                OrderBy(Function(item) If(item.Rank = CommandRank.Primary, -1, CInt(item.Rank))).ToList()
        End Function

        Friend Shared Function More(commands As KitCommand(), hasPart As Func(Of String, Boolean)) As List(Of KitCommand)
            Return Placed(commands, CommandPlace.More, hasPart).
                OrderBy(Function(item) item.Rank = CommandRank.Destructive).ToList()
        End Function

        Friend Shared Function RowMenu(commands As KitCommand(), defaultCommandId As String,
                                       hasPart As Func(Of String, Boolean)) As List(Of KitCommand)
            Return Placed(commands, CommandPlace.RowMenu, hasPart).
                OrderBy(Function(item) item.Rank = CommandRank.Destructive).
                ThenByDescending(Function(item) String.Equals(item.Id, defaultCommandId, StringComparison.Ordinal)).
                ToList()
        End Function

        Private Shared Function Placed(commands As KitCommand(), place As CommandPlace,
                                       hasPart As Func(Of String, Boolean)) As IEnumerable(Of KitCommand)
            Return If(commands, Array.Empty(Of KitCommand)()).Where(
                Function(item) item IsNot Nothing AndAlso (item.Place And place) <> 0 AndAlso
                    (item.Visible Is Nothing OrElse item.Visible.Invoke()) AndAlso
                    (String.IsNullOrEmpty(item.Part) OrElse (hasPart IsNot Nothing AndAlso hasPart(item.Part))))
        End Function

        Friend Shared Function OverflowCount(widths As IReadOnlyList(Of Double), gaps As IReadOnlyList(Of Double),
                                             moreWidth As Double, available As Double,
                                             firstIsPrimary As Boolean) As Integer
            Dim used As Double = moreWidth
            For i As Integer = 0 To widths.Count - 1
                used += widths(i) + gaps(i)
            Next

            Dim count As Integer = 0
            Dim firstRemovable As Integer = If(firstIsPrimary, 1, 0)
            For i As Integer = widths.Count - 1 To firstRemovable Step -1
                If used <= available Then Exit For
                used -= widths(i) + gaps(i)
                count += 1
            Next
            Return count
        End Function

        Friend Shared Function ByShortcut(commands As IEnumerable(Of KitCommand), key As Key,
                                          modifiers As ModifierKeys) As KitCommand
            If key = Key.None OrElse (modifiers And ModifierKeys.Windows) <> 0 Then Return Nothing
            Dim shortcut As String =
                If((modifiers And ModifierKeys.Control) <> 0, "Ctrl+", "") &
                If((modifiers And ModifierKeys.Shift) <> 0, "Shift+", "") &
                If((modifiers And ModifierKeys.Alt) <> 0, "Alt+", "") &
                If(key >= Key.D0 AndAlso key <= Key.D9, ChrW(AscW("0"c) + CInt(key) - CInt(Key.D0)).ToString(), key.ToString())
            Return commands.FirstOrDefault(Function(item) item IsNot Nothing AndAlso
                String.Equals(item.Shortcut, shortcut, StringComparison.OrdinalIgnoreCase))
        End Function
    End Class
End Namespace
