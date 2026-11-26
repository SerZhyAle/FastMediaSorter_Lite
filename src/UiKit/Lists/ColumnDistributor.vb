Namespace Lists
    Public Structure ColumnRequest
        Public Id As String
        Public MinWidth As Double
        Public MaxWidth As Double
        Public Weight As Double
        Public ContentWidth As Double
        Public Priority As Integer
        Public Required As Boolean
        Public UserWidth As Double
    End Structure

    Public Structure ColumnResult
        Public Id As String
        Public Width As Double
        Public Left As Boolean
    End Structure

    Public NotInheritable Class ColumnDistributor
        Private Sub New()
        End Sub

        Public Shared Function Distribute(columns As IReadOnlyList(Of ColumnRequest), available As Double,
                                          Optional userSizing As Boolean = False) As ColumnResult()
            If columns Is Nothing Then Throw New ArgumentNullException(NameOf(columns))
            If Not Double.IsFinite(available) OrElse available < 0 Then
                Throw New ArgumentOutOfRangeException(NameOf(available))
            End If
            If columns.Count = 0 Then Return Array.Empty(Of ColumnResult)()

            Dim results(columns.Count - 1) As ColumnResult
            For i As Integer = 0 To columns.Count - 1
                Dim column = columns(i)
                Dim width As Double = column.MinWidth
                If userSizing AndAlso column.UserWidth > 0 Then
                    width = column.UserWidth
                ElseIf column.Weight = 0 Then
                    width = Math.Max(width, Math.Min(column.ContentWidth, Cap(column)))
                End If
                results(i) = New ColumnResult With {.Id = column.Id, .Width = width}
            Next

            Dim remaining As Double = available - results.Sum(Function(column) column.Width)
            Dim removable = Enumerable.Range(0, columns.Count).
                Where(Function(i) columns(i).Priority > 0 AndAlso Not columns(i).Required AndAlso
                      Not (userSizing AndAlso columns(i).UserWidth > 0)).
                OrderByDescending(Function(i) columns(i).Priority).
                ThenByDescending(Function(i) i)

            For Each index As Integer In removable
                If remaining >= 0 Then Exit For
                remaining += results(index).Width
                results(index).Width = 0
                results(index).Left = True
            Next

            Dim visible = Enumerable.Range(0, columns.Count).Where(Function(i) Not results(i).Left).ToArray()
            If visible.Length = 0 Then Return results

            Dim flexible = visible.Where(Function(i) Not (userSizing AndAlso columns(i).UserWidth > 0)).ToArray()
            Dim weighted = flexible.Where(Function(i) columns(i).Weight > 0).ToArray()

            While remaining > 0
                Dim active = weighted.Where(Function(i) results(i).Width < Cap(columns(i))).ToArray()
                If active.Length = 0 Then Exit While
                Dim totalWeight As Double = active.Sum(Function(i) columns(i).Weight)
                Dim supplied As Double = 0
                For Each index As Integer In active
                    Dim share As Double = remaining * (columns(index).Weight / totalWeight)
                    Dim add As Double = Math.Min(share, Cap(columns(index)) - results(index).Width)
                    results(index).Width += add
                    supplied += add
                Next
                If supplied <= 0 Then Exit While
                remaining -= supplied
                If remaining < 0.000000001 Then Exit While
            End While

            If flexible.Length = 0 Then Return results
            Dim last As Integer = flexible.Last()
            If remaining > 0 Then
                Dim recipient As Integer = If(weighted.Length > 0, weighted.Last(), last)
                results(recipient).Width += remaining
            ElseIf remaining < 0 AndAlso Not userSizing Then
                ' A viewport narrower than the required columns still needs a bounded layout.
                Dim factor As Double = available / (available - remaining)
                For Each index As Integer In flexible
                    results(index).Width *= factor
                Next
            End If

            Dim widthToUse As Double = If(userSizing AndAlso remaining < 0,
                                          results.Sum(Function(column) column.Width), available)
            For Each index As Integer In flexible
                results(index).Width = Math.Floor(results(index).Width)
            Next
            results(last).Width += Math.Max(0, widthToUse - results.Sum(Function(column) column.Width))
            Return results
        End Function

        Private Shared Function Cap(column As ColumnRequest) As Double
            Return If(column.MaxWidth > 0, column.MaxWidth, Double.PositiveInfinity)
        End Function
    End Class
End Namespace
