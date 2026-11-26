Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ListOrderFacts
    <Fact>
    Public Async Function FilterUsesAllWordsAndAnEmptyFacetMatchesAll() As Task
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(20), New List(Of String)())
        spec.FilterText = Function(row) row.Name
        spec.Facets = {New ListFacet(Of FixtureOperation)("enabled", "Enabled", Function() Nothing,
                                                          Function(row, choice) False)}
        Dim source = spec.CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)
        Dim query As New ListQuery With {
            .FilterText = "ФОТО 12",
            .Facets = New Dictionary(Of String, String) From {{"enabled", ""}}
        }
        Dim matched As Integer

        Dim visible = ListOrder.Project(source, rows, query, CultureInfo.GetCultureInfo("ru"), matched)

        Assert.Equal(1, matched)
        Assert.Equal("op00011", Assert.Single(visible).Key)
    End Function

    <Fact>
    Public Async Function EqualSortKeysPreserveLoadOrder() As Task
        Dim data = ListFixtures.Rows(3)
        For Each row In data
            row.Name = "Same"
        Next
        data.Reverse()
        Dim source = ListFixtures.Operations(data, New List(Of String)()).CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)
        Dim matched As Integer

        Dim visible = ListOrder.Project(source, rows, New ListQuery With {.SortColumn = "name"},
                                        CultureInfo.InvariantCulture, matched)
        Assert.Equal(rows, visible)
    End Function

    <Fact>
    Public Async Function CollapsedGroupKeepsOnlyItsHeaderAndCountsItsRows() As Task
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(4), New List(Of String)())
        spec.GroupKey = Function(row) "all"
        spec.GroupCaption = Function(key) "All"
        Dim source = spec.CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)
        Dim query As New ListQuery With {.CollapsedGroups = New HashSet(Of String) From {"all"}}
        Dim matched As Integer

        Dim visible = ListOrder.Project(source, rows, query, CultureInfo.InvariantCulture, matched)

        Dim header = Assert.Single(visible)
        Assert.Equal(4, matched)
        Assert.Equal("group:all", header.Key)
        Assert.True(header.IsGroup)
        Assert.True(header.IsCollapsed)
        Assert.Equal(4, header.GroupCount)
        Assert.Null(header.IsChecked)
    End Function
End Class
