Imports System.Collections.ObjectModel
Imports System.Collections.Specialized
Imports Fms.UiKit.Lists
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class KeyedSyncFacts
    Private NotInheritable Class Item
        Public Sub New(id As String, Optional caption As String = Nothing)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
    End Class

    <Fact>
    Public Sub K3_UnchangedRefreshPreservesObjectsAndSendsNoEvents()
        Dim original As New Item("A")
        Dim target As New ObservableCollection(Of Item) From {original}
        AddHandler target.CollectionChanged, Sub(sender, e) Assert.Fail("Unchanged collection was modified.")

        Dim count = KeyedSync.Apply(target, {New Item("A")}, Function(row) row.Id, Function(a, b) a.Caption = b.Caption)

        Assert.Equal(New SyncCounts(), count)
        Assert.Same(original, target(0))
    End Sub

    <Fact>
    Public Sub K3_RefreshReportsEachCollectionChangeInOrder()
        Dim a As New Item("A")
        Dim c As New Item("C")
        Dim replacement As New Item("B", "Updated")
        Dim e As New Item("E")
        Dim target As New ObservableCollection(Of Item) From {a, New Item("B"), c, New Item("D")}
        Dim events As New List(Of NotifyCollectionChangedAction)()
        AddHandler target.CollectionChanged, Sub(sender, change) events.Add(change.Action)

        Dim count = KeyedSync.Apply(target, {New Item("A"), New Item("C"), replacement, e},
                                    Function(row) row.Id, Function(left, right) left.Caption = right.Caption)

        Assert.Equal(New SyncCounts With {.Added = 1, .Removed = 1, .Moved = 1, .Changed = 1}, count)
        Assert.Equal({NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Move,
                      NotifyCollectionChangedAction.Replace, NotifyCollectionChangedAction.Add}, events)
        Assert.Equal({a, c, replacement, e}, target)
    End Sub

    <Fact>
    Public Sub K3_InvalidInputThrowsBeforeChangingTheCollection()
        Dim original As New Item("A")
        Dim target As New ObservableCollection(Of Item) From {original}

        Dim failure = Assert.Throws(Of ArgumentException)(
            Sub() KeyedSync.Apply(target, {New Item("B"), New Item("B")}, Function(row) row.Id, Nothing))

        Assert.Contains("'B'", failure.Message)
        Assert.Same(original, Assert.Single(target))
    End Sub
End Class
