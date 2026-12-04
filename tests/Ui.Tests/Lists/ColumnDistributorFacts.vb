Imports Sza.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ColumnDistributorFacts
    <Theory>
    <InlineData(600)>
    <InlineData(900)>
    <InlineData(1400)>
    <InlineData(2000)>
    Public Sub K2_ColumnsFillTheViewportInWholePixels(width As Integer)
        Dim result = ColumnDistributor.Distribute(FixtureColumns(), width)
        Assert.Equal(CDbl(width), result.Sum(Function(column) column.Width))
        Assert.All(result, Sub(column) Assert.Equal(Math.Floor(column.Width), column.Width))
        Assert.DoesNotContain(result, Function(column) column.Left)
    End Sub

    <Theory>
    <InlineData(300, 2)>
    <InlineData(200, 1)>
    Public Sub K2_HighestPrioritiesLeaveFirstAndRequiredColumnRemains(width As Integer, visibleCount As Integer)
        Dim result = ColumnDistributor.Distribute(FixtureColumns(), width)
        Dim expected As String() = If(visibleCount = 2, {"name", "next"}, {"name"})
        Assert.Equal(expected, result.Where(Function(column) Not column.Left).Select(Function(column) column.Id))
        Assert.Equal(CDbl(width), result.Sum(Function(column) column.Width))
    End Sub

    <Fact>
    Public Sub K2_CapPassesItsShareToTheOtherWeightedColumn()
        Dim result = ColumnDistributor.Distribute({
            New ColumnRequest With {.Id = "short", .MinWidth = 60, .MaxWidth = 70, .Weight = 1},
            New ColumnRequest With {.Id = "long", .MinWidth = 60, .Weight = 1}
        }, 200)
        Assert.Equal(70.0, result(0).Width)
        Assert.Equal(130.0, result(1).Width)
    End Sub

    <Fact>
    Public Sub K2_FixedContentColumnsGiveTheRemainderToTheLast()
        Dim cols = FixtureColumns()
        Dim result = ColumnDistributor.Distribute({cols(2), cols(4)}, 200)
        Assert.Equal(110.0, result(0).Width)
        Assert.Equal(90.0, result(1).Width)
    End Sub

    <Fact>
    Public Sub K2_ExplicitWidthMayExceedTheViewport()
        Dim cols = FixtureColumns()
        cols(0).UserWidth = 500
        Dim result = ColumnDistributor.Distribute(cols, 300, userSizing:=True)
        Assert.Equal(500.0, result(0).Width)
        Assert.True(result.Sum(Function(column) column.Width) > 300)
    End Sub

    Private Shared Function FixtureColumns() As ColumnRequest()
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(0), New List(Of String)())
        Return spec.Columns.Select(Function(column) New ColumnRequest With {
            .Id = column.Id, .MinWidth = column.MinWidth, .MaxWidth = column.MaxWidth,
            .Weight = column.Weight, .Priority = column.Priority, .Required = column.Required,
            .ContentWidth = column.MinWidth
        }).ToArray()
    End Function
End Class
