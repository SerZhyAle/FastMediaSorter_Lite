Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class ListSourceFacts
    <Fact>
    Public Async Function ProjectionPreservesOrderAndEveryColumn() As Task
        Dim data = ListFixtures.Rows(100)
        Dim source = ListFixtures.Operations(data, New List(Of String)()).CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)

        Assert.Equal(data.Select(Function(row) row.Id), rows.Select(Function(row) row.Key))
        Assert.All(rows, Sub(row) Assert.Equal(5, row.Cells.Count))
        Assert.Equal("Не назначен", rows(3).Cell("next").Text)
        Assert.True(rows(3).Cell("source").IsLtr)
    End Function

    <Fact>
    Public Sub EveryValueARowCanCutIsKeptWholeForItsTooltip()
        Dim name = ColumnInfo.FromColumn(New ListColumn(Of String)("name", "Name", Function(r) r))
        Dim note = ColumnInfo.FromColumn(
            New ListColumn(Of String)("note", "Note", Function(r) r) With {.Trim = ColumnTrim.Wrap})
        Dim cells = {New KitCell("name", "a.jpg", "D:\pictures", Nothing, Tone.Neutral, False, False, Nothing),
                     New KitCell("note", "wrapped, never cut", Nothing, Nothing, Tone.Neutral, False, False, Nothing)}
        Dim row As New KitRow("k", cells, Tone.Neutral, Nothing, Nothing)

        Assert.Equal("a.jpg" & vbLf & "D:\pictures", KitRowPresenter.WholeRowText(row, {name, note}))
        Assert.Equal("", KitRowPresenter.WholeCellText(note, cells(1)))
        Assert.Null(KitRowPresenter.WholeRowText(row, {note}))
    End Sub

    <Fact>
    Public Async Function MissingDateSortsLastInEitherDirection() As Task
        Dim source = ListFixtures.Operations(ListFixtures.Rows(4), New List(Of String)()).CreateSource()
        Dim rows = Await source.LoadAsync(CancellationToken.None)

        Assert.True(source.Compare(rows(3), rows(0), "next", False, CultureInfo.InvariantCulture) > 0)
        Assert.True(source.Compare(rows(3), rows(0), "next", True, CultureInfo.InvariantCulture) > 0)
        Assert.True(source.Compare(rows(1), rows(0), "next", True, CultureInfo.InvariantCulture) < 0)
    End Function

    <Fact>
    Public Async Function ComparisonAndCheckCallbacksReceiveTypedRows() As Task
        Dim data = ListFixtures.Rows(2)
        Dim source = ListFixtures.Operations(data, New List(Of String)()).CreateSource()
        Dim first = Await source.LoadAsync(CancellationToken.None)
        data(0) = ListFixtures.Rows(1)(0)
        Dim second = Await source.LoadAsync(CancellationToken.None)
        Assert.True(source.SameRow(first(0), second(0)))

        data(0).Name = "Renamed"
        Dim third = Await source.LoadAsync(CancellationToken.None)
        Assert.False(source.SameRow(first(0), third(0)))

        source.SetChecked(third(0), False)
        Assert.False(data(0).Enabled)
        Assert.Equal(False, third(0).IsChecked)
    End Function

    <Fact>
    Public Async Function FaultingColumnLeavesTheListAndOtherCellsUsable() As Task
        Dim spec = ListFixtures.Operations(ListFixtures.Rows(2), New List(Of String)())
        Dim kind = New ListColumn(Of FixtureOperation)("fault", "Fault", AddressOf FailColumn)
        spec.Columns = spec.Columns.Append(kind).ToArray()
        Dim rows = Await spec.CreateSource().LoadAsync(CancellationToken.None)

        Assert.Equal(2, rows.Count)
        Assert.Equal("", rows(0).Cell("fault").Text)
        Assert.Equal(Tone.Danger, rows(0).Tone)
        Assert.NotEmpty(rows(0).Cell("name").Text)
    End Function

    <Fact>
    Public Async Function AlreadyCancelledLoadThrowsWithoutInvokingTheLoader() As Task
        Dim called As Boolean = False
        Dim spec As New ListSpec(Of String)("cancelled", Function(row) row,
            Function(cancel)
                called = True
                Return Task.FromResult(Of IReadOnlyList(Of String))(Array.Empty(Of String)())
            End Function)
        Dim cancelled As New CancellationToken(True)

        Await Assert.ThrowsAnyAsync(Of OperationCanceledException)(
            Async Function()
                Await spec.CreateSource().LoadAsync(cancelled)
            End Function)
        Assert.False(called)
    End Function

    Private Shared Function FailColumn(row As FixtureOperation) As String
        Throw New InvalidOperationException("The fixture column failed.")
    End Function
End Class
