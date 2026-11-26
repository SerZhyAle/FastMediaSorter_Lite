Imports System.Collections.ObjectModel

Namespace Lists
    Public Structure SyncCounts
        Public Added As Integer
        Public Removed As Integer
        Public Moved As Integer
        Public Changed As Integer
    End Structure

    Public NotInheritable Class KeyedSync
        Private Sub New()
        End Sub

        Public Shared Function Apply(Of TRow)(target As ObservableCollection(Of TRow),
                                              fresh As IReadOnlyList(Of TRow),
                                              key As Func(Of TRow, String),
                                              same As Func(Of TRow, TRow, Boolean)) As SyncCounts
            Dim freshKeys As New HashSet(Of String)(StringComparer.Ordinal)
            Dim order As New List(Of String)(fresh.Count)
            For Each row As TRow In fresh
                Dim id As String = key(row)
                If id Is Nothing OrElse Not freshKeys.Add(id) Then
                    Throw New ArgumentException($"Invalid or duplicate row key '{id}'.", NameOf(fresh))
                End If
                order.Add(id)
            Next

            Dim targetKeys As New List(Of String)(target.Select(key))
            Dim counts As New SyncCounts()
            For i As Integer = target.Count - 1 To 0 Step -1
                If freshKeys.Contains(targetKeys(i)) Then Continue For
                target.RemoveAt(i)
                targetKeys.RemoveAt(i)
                counts.Removed += 1
            Next

            For i As Integer = 0 To fresh.Count - 1
                Dim id As String = order(i)
                Dim previous As Integer = If(i < target.Count, targetKeys.IndexOf(id, i), -1)
                If previous < 0 Then
                    target.Insert(i, fresh(i))
                    targetKeys.Insert(i, id)
                    counts.Added += 1
                    Continue For
                End If
                If previous <> i Then
                    target.Move(previous, i)
                    targetKeys.RemoveAt(previous)
                    targetKeys.Insert(i, id)
                    counts.Moved += 1
                End If
                If same Is Nothing OrElse Not same(target(i), fresh(i)) Then
                    target(i) = fresh(i)
                    counts.Changed += 1
                End If
            Next

            Return counts
        End Function
    End Class
End Namespace
