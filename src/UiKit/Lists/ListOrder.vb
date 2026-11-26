Imports System.Globalization
Imports Fms.UiKit.Model

Namespace Lists
    Friend NotInheritable Class ListQuery
        Friend SortColumn As String
        Friend SortDescending As Boolean
        Friend FilterText As String
        Friend Facets As IReadOnlyDictionary(Of String, String)
        Friend CollapsedGroups As ISet(Of String)
    End Class

    Friend NotInheritable Class ListOrder
        Private Sub New()
        End Sub

        Friend Shared Function Project(source As IListSource, loaded As IReadOnlyList(Of KitRow),
                                       query As ListQuery, culture As CultureInfo,
                                       ByRef matched As Integer) As List(Of KitRow)
            Const filterOptions As CompareOptions = CompareOptions.IgnoreCase Or CompareOptions.IgnoreNonSpace
            Dim words As String() = If(query.FilterText, "").Split(DirectCast(Nothing, Char()), StringSplitOptions.RemoveEmptyEntries)
            Dim result As New List(Of KitRow)(loaded.Count)
            For Each row As KitRow In loaded
                If query.Facets IsNot Nothing AndAlso
                    Not query.Facets.All(Function(facet) source.MatchesFacet(row, facet.Key, facet.Value)) Then Continue For
                If words.Length > 0 Then
                    Dim text As String = If(source.FilterText(row), "")
                    If Not words.All(Function(word) culture.CompareInfo.IndexOf(text, word, filterOptions) >= 0) Then Continue For
                End If
                result.Add(row)
            Next

            matched = result.Count
            If Not String.IsNullOrEmpty(query.SortColumn) Then
                Dim order = Comparer(Of KitRow).Create(
                    Function(left, right) source.Compare(left, right, query.SortColumn, query.SortDescending, culture))
                result = result.OrderBy(Function(row) row, order).ToList()
            End If
            If Not source.IsGrouped Then Return result

            Dim groups = result.GroupBy(Function(row) If(source.GroupKeyOf(row), ""), StringComparer.Ordinal).ToArray()
            Dim groupsByKey = groups.ToDictionary(Function(group) group.Key, StringComparer.Ordinal)
            Dim ordered = If(source.GroupOrder(), Array.Empty(Of String)()).Concat(groups.Select(Function(group) group.Key)).
                Distinct(StringComparer.Ordinal)
            Dim drawn As New List(Of KitRow)(result.Count + groups.Length)
            For Each groupKey As String In ordered
                Dim group As IGrouping(Of String, KitRow) = Nothing
                If groupKey Is Nothing OrElse Not groupsByKey.TryGetValue(groupKey, group) Then Continue For
                Dim isCollapsed As Boolean = query.CollapsedGroups IsNot Nothing AndAlso query.CollapsedGroups.Contains(groupKey)
                Dim isChecked As Boolean? = Nothing
                If source.HasCheckColumn Then
                    If group.All(Function(row) row.IsChecked.GetValueOrDefault()) Then
                        isChecked = True
                    ElseIf group.All(Function(row) row.IsChecked.HasValue AndAlso Not row.IsChecked.Value) Then
                        isChecked = False
                    End If
                End If
                drawn.Add(New KitRow("group:" & groupKey, Array.Empty(Of KitCell)(), Tone.Neutral, isChecked, Nothing,
                                     isGroup:=True, groupCaption:=source.GroupCaptionOf(groupKey),
                                     groupCount:=group.Count(), isCollapsed:=isCollapsed))
                If Not isCollapsed Then drawn.AddRange(group)
            Next
            Return drawn
        End Function
    End Class
End Namespace
