Imports System.Collections.ObjectModel

Namespace Lists

    ''' <summary>Selection, cursor and mark state keyed by row id; preserves keys across refreshes.</summary>
    Friend NotInheritable Class ListSelection
        Implements IListSelection

        Private ReadOnly _rowsProvider As Func(Of IReadOnlyList(Of KitRow))
        Private ReadOnly _multiSelect As Boolean
        Private ReadOnly _markMode As Boolean
        Private ReadOnly _selected As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _marked As New HashSet(Of String)(StringComparer.Ordinal)
        Private _cursorKey As String
        Private _anchorKey As String

        Friend Sub New(rowsProvider As Func(Of IReadOnlyList(Of KitRow)), multiSelect As Boolean, markMode As Boolean)
            If rowsProvider Is Nothing Then Throw New ArgumentNullException(NameOf(rowsProvider))
            _rowsProvider = rowsProvider
            _multiSelect = multiSelect
            _markMode = markMode
        End Sub

        Public ReadOnly Property Keys As IReadOnlyList(Of String) Implements IListSelection.Keys
            Get
                Dim ordered As New List(Of String)()
                For Each row As KitRow In CurrentRows()
                    If Not row.IsGroup AndAlso _selected.Contains(row.Key) Then
                        ordered.Add(row.Key)
                    End If
                Next
                Return New ReadOnlyCollection(Of String)(ordered)
            End Get
        End Property

        Public ReadOnly Property CursorKey As String Implements IListSelection.CursorKey
            Get
                Return _cursorKey
            End Get
        End Property

        Public ReadOnly Property MarkedKeys As IReadOnlyList(Of String) Implements IListSelection.MarkedKeys
            Get
                Dim ordered As New List(Of String)()
                For Each row As KitRow In CurrentRows()
                    If Not row.IsGroup AndAlso _marked.Contains(row.Key) Then
                        ordered.Add(row.Key)
                    End If
                Next
                Return New ReadOnlyCollection(Of String)(ordered)
            End Get
        End Property

        Friend ReadOnly Property AnchorKey As String
            Get
                Return _anchorKey
            End Get
        End Property

        Public Event Changed As EventHandler Implements IListSelection.Changed
        Friend Event CursorChanged As EventHandler

        Public Sub [Select](keys As IEnumerable(Of String)) Implements IListSelection.Select
            Dim rows = CurrentRows()
            Dim valid As New HashSet(Of String)(StringComparer.Ordinal)
            For Each r As KitRow In rows
                If Not r.IsGroup Then valid.Add(r.Key)
            Next

            Dim nextSelected As New HashSet(Of String)(StringComparer.Ordinal)
            Dim firstPicked As String = Nothing
            If keys IsNot Nothing Then
                For Each k As String In keys
                    If k Is Nothing OrElse Not valid.Contains(k) Then Continue For
                    If nextSelected.Add(k) Then
                        If firstPicked Is Nothing Then firstPicked = k
                        If Not _multiSelect Then Exit For
                    End If
                Next
            End If

            Dim selectionChanged As Boolean = Not _selected.SetEquals(nextSelected)
            Dim nextCursor As String = _cursorKey
            If firstPicked IsNot Nothing AndAlso (String.IsNullOrEmpty(nextCursor) OrElse Not nextSelected.Contains(nextCursor)) Then
                nextCursor = firstPicked
            End If
            Dim cursorMoved As Boolean = Not String.Equals(_cursorKey, nextCursor, StringComparison.Ordinal)

            If Not selectionChanged AndAlso Not cursorMoved Then Return
            _selected.Clear()
            For Each k As String In nextSelected
                _selected.Add(k)
            Next
            _cursorKey = nextCursor
            If firstPicked IsNot Nothing Then _anchorKey = nextCursor

            If selectionChanged OrElse cursorMoved Then RaiseEvent Changed(Me, EventArgs.Empty)
            If cursorMoved Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub SelectAll() Implements IListSelection.SelectAll
            If Not _multiSelect Then Return
            Dim rows = CurrentRows()
            Dim nextSelected As New HashSet(Of String)(StringComparer.Ordinal)
            Dim firstKey As String = Nothing
            For Each r As KitRow In rows
                If r.IsGroup Then Continue For
                nextSelected.Add(r.Key)
                If firstKey Is Nothing Then firstKey = r.Key
            Next
            Dim selectionChanged As Boolean = Not _selected.SetEquals(nextSelected)
            Dim nextCursor As String = If(String.IsNullOrEmpty(_cursorKey), firstKey, _cursorKey)
            Dim cursorMoved As Boolean = Not String.Equals(_cursorKey, nextCursor, StringComparison.Ordinal)
            If Not selectionChanged AndAlso Not cursorMoved Then Return
            _selected.Clear()
            For Each k As String In nextSelected
                _selected.Add(k)
            Next
            _cursorKey = nextCursor
            RaiseEvent Changed(Me, EventArgs.Empty)
            If cursorMoved Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub Clear() Implements IListSelection.Clear
            If _selected.Count = 0 Then Return
            _selected.Clear()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub Reset()
            Dim hadSelection As Boolean = _selected.Count > 0 OrElse _marked.Count > 0
            Dim hadCursor As Boolean = Not String.IsNullOrEmpty(_cursorKey)
            _anchorKey = Nothing
            If Not hadSelection AndAlso Not hadCursor Then Return
            For Each r As KitRow In CurrentRows()
                If Not r.IsGroup Then r.SetMarked(False)
            Next
            _selected.Clear()
            _marked.Clear()
            _cursorKey = Nothing
            RaiseEvent Changed(Me, EventArgs.Empty)
            If hadCursor Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Public Sub Invert() Implements IListSelection.Invert
            Dim rows = CurrentRows()
            If _markMode Then
                Dim changedAny As Boolean = False
                For Each r As KitRow In rows
                    If r.IsGroup Then Continue For
                    Dim nowMarked As Boolean = Not _marked.Contains(r.Key)
                    If nowMarked Then
                        _marked.Add(r.Key)
                    Else
                        _marked.Remove(r.Key)
                    End If
                    r.SetMarked(nowMarked)
                    changedAny = True
                Next
                If changedAny Then RaiseEvent Changed(Me, EventArgs.Empty)
                Return
            End If

            If Not _multiSelect Then Return
            Dim nextSelected As New HashSet(Of String)(StringComparer.Ordinal)
            For Each r As KitRow In rows
                If r.IsGroup Then Continue For
                If Not _selected.Contains(r.Key) Then nextSelected.Add(r.Key)
            Next
            If _selected.SetEquals(nextSelected) Then Return
            _selected.Clear()
            For Each k As String In nextSelected
                _selected.Add(k)
            Next
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Sub SetMark(key As String, marked As Boolean) Implements IListSelection.SetMark
            If Not _markMode OrElse String.IsNullOrEmpty(key) Then Return
            Dim row As KitRow = FindRow(key)
            If row Is Nothing OrElse row.IsGroup Then Return
            Dim changedAny As Boolean = If(marked, _marked.Add(key), _marked.Remove(key))
            row.SetMarked(marked)
            If changedAny Then RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Function IsSelected(key As String) As Boolean
            Return key IsNot Nothing AndAlso _selected.Contains(key)
        End Function

        Friend Function IsMarked(key As String) As Boolean
            Return key IsNot Nothing AndAlso _marked.Contains(key)
        End Function

        Friend Sub SetCursorOnly(key As String)
            If String.Equals(_cursorKey, key, StringComparison.Ordinal) Then Return
            _cursorKey = key
            RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub SelectSingle(key As String)
            Dim row = FindRow(key)
            If row Is Nothing Then Return
            If row.IsGroup Then
                SetCursorOnly(key)
                Return
            End If
            Dim selChanged As Boolean = Not (_selected.Count = 1 AndAlso _selected.Contains(key))
            Dim curChanged As Boolean = Not String.Equals(_cursorKey, key, StringComparison.Ordinal)
            _selected.Clear()
            _selected.Add(key)
            _cursorKey = key
            _anchorKey = key
            If selChanged Then RaiseEvent Changed(Me, EventArgs.Empty)
            If curChanged Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub ToggleKey(key As String)
            Dim row = FindRow(key)
            If row Is Nothing OrElse row.IsGroup Then
                If row IsNot Nothing Then SetCursorOnly(key)
                Return
            End If
            If Not _multiSelect Then
                SelectSingle(key)
                Return
            End If
            If Not _selected.Remove(key) Then _selected.Add(key)
            Dim curChanged As Boolean = Not String.Equals(_cursorKey, key, StringComparison.Ordinal)
            _cursorKey = key
            _anchorKey = key
            RaiseEvent Changed(Me, EventArgs.Empty)
            If curChanged Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub ExtendRangeTo(key As String, additive As Boolean)
            If Not _multiSelect Then
                SelectSingle(key)
                Return
            End If
            Dim rows = CurrentRows()
            Dim targetIdx As Integer = IndexOfKey(rows, key)
            If targetIdx < 0 Then Return
            Dim anchorIdx As Integer = IndexOfKey(rows, If(_anchorKey, _cursorKey))
            If anchorIdx < 0 Then anchorIdx = targetIdx
            Dim lo As Integer = Math.Min(anchorIdx, targetIdx)
            Dim hi As Integer = Math.Max(anchorIdx, targetIdx)
            Dim nextSelected As New HashSet(Of String)(StringComparer.Ordinal)
            If additive Then
                For Each k As String In _selected
                    nextSelected.Add(k)
                Next
            End If
            For i As Integer = lo To hi
                If Not rows(i).IsGroup Then nextSelected.Add(rows(i).Key)
            Next
            Dim selChanged As Boolean = Not _selected.SetEquals(nextSelected)
            Dim curChanged As Boolean = Not String.Equals(_cursorKey, key, StringComparison.Ordinal)
            _selected.Clear()
            For Each k As String In nextSelected
                _selected.Add(k)
            Next
            _cursorKey = key
            If selChanged Then RaiseEvent Changed(Me, EventArgs.Empty)
            If curChanged Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Friend Sub ApplyFromControl(selectedKeys As IEnumerable(Of String), cursorKey As String)
            Dim rows = CurrentRows()
            Dim valid As New HashSet(Of String)(StringComparer.Ordinal)
            For Each r As KitRow In rows
                If Not r.IsGroup Then valid.Add(r.Key)
            Next
            Dim nextSelected As New HashSet(Of String)(StringComparer.Ordinal)
            If selectedKeys IsNot Nothing Then
                For Each k As String In selectedKeys
                    If k IsNot Nothing AndAlso valid.Contains(k) Then
                        nextSelected.Add(k)
                        If Not _multiSelect Then Exit For
                    End If
                Next
            End If
            Dim selChanged As Boolean = Not _selected.SetEquals(nextSelected)
            Dim nextCursor As String = cursorKey
            Dim curChanged As Boolean = Not String.Equals(_cursorKey, nextCursor, StringComparison.Ordinal)
            If Not selChanged AndAlso Not curChanged Then Return
            _selected.Clear()
            For Each k As String In nextSelected
                _selected.Add(k)
            Next
            _cursorKey = nextCursor
            If Not String.IsNullOrEmpty(nextCursor) Then _anchorKey = nextCursor
            If selChanged Then RaiseEvent Changed(Me, EventArgs.Empty)
            If curChanged Then RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Reconciles selection and cursor after rows change. Keeps surviving selected keys without
        ''' raising Changed; moves a vanished cursor to the same index (clamped) and raises Changed + CursorChanged once.</summary>
        Friend Sub SyncAfterRowsChanged(previousCursorIndex As Integer)
            Dim rows = CurrentRows()
            Dim allKeys As New HashSet(Of String)(StringComparer.Ordinal)
            Dim dataKeys As New HashSet(Of String)(StringComparer.Ordinal)
            For Each r As KitRow In rows
                allKeys.Add(r.Key)
                If Not r.IsGroup Then
                    dataKeys.Add(r.Key)
                    r.SetMarked(_marked.Contains(r.Key))
                End If
            Next

            _selected.RemoveWhere(Function(k) Not dataKeys.Contains(k))
            _marked.RemoveWhere(Function(k) Not dataKeys.Contains(k))

            If String.IsNullOrEmpty(_cursorKey) OrElse allKeys.Contains(_cursorKey) Then
                Return
            End If

            Dim nextCursor As String = Nothing
            If rows.Count > 0 Then
                Dim idx As Integer = Math.Max(0, Math.Min(previousCursorIndex, rows.Count - 1))
                nextCursor = rows(idx).Key
                If rows(idx).IsGroup Then
                    ' Prefer nearest non-group row if available.
                    Dim found As String = Nothing
                    For i As Integer = idx + 1 To rows.Count - 1
                        If Not rows(i).IsGroup Then
                            found = rows(i).Key
                            Exit For
                        End If
                    Next
                    If found Is Nothing Then
                        For i As Integer = idx - 1 To 0 Step -1
                            If Not rows(i).IsGroup Then
                                found = rows(i).Key
                                Exit For
                            End If
                        Next
                    End If
                    If found IsNot Nothing Then nextCursor = found
                End If
            End If

            _cursorKey = nextCursor
            _anchorKey = nextCursor
            If nextCursor IsNot Nothing AndAlso dataKeys.Contains(nextCursor) AndAlso _selected.Count = 0 Then
                _selected.Add(nextCursor)
            End If
            RaiseEvent Changed(Me, EventArgs.Empty)
            RaiseEvent CursorChanged(Me, EventArgs.Empty)
        End Sub

        Friend Function CursorIndex() As Integer
            Return IndexOfKey(CurrentRows(), _cursorKey)
        End Function

        Private Function CurrentRows() As IReadOnlyList(Of KitRow)
            Dim r = _rowsProvider.Invoke()
            Return If(r, Array.Empty(Of KitRow)())
        End Function

        Private Function FindRow(key As String) As KitRow
            If key Is Nothing Then Return Nothing
            For Each r As KitRow In CurrentRows()
                If String.Equals(r.Key, key, StringComparison.Ordinal) Then Return r
            Next
            Return Nothing
        End Function

        Private Shared Function IndexOfKey(rows As IReadOnlyList(Of KitRow), key As String) As Integer
            If key Is Nothing Then Return -1
            For i As Integer = 0 To rows.Count - 1
                If String.Equals(rows(i).Key, key, StringComparison.Ordinal) Then Return i
            Next
            Return -1
        End Function

    End Class

End Namespace
