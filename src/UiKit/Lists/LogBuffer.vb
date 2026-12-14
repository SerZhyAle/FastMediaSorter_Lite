Imports System.Collections
Imports System.Collections.Specialized
Imports System.ComponentModel

Namespace Lists

    ''' <summary>One held line of a log. Its own object, so two equal texts stay two lines.</summary>
    Friend NotInheritable Class LogLine

        ''' <summary>The longest text a row draws; what gets copied is still the whole line.</summary>
        Friend Const DrawnLimit As Integer = 4000

        Friend Sub New(number As Long, whole As String)
            Me.Number = number
            Me.Whole = whole
            If whole.Length <= DrawnLimit Then
                Text = whole
            Else
                ' Never half of a surrogate pair.
                Dim cut As Integer = If(Char.IsHighSurrogate(whole(DrawnLimit - 1)), DrawnLimit - 1, DrawnLimit)
                Text = whole.Substring(0, cut) & ".."
            End If
        End Sub

        ''' <summary>The running number of the line: the line after it has the next one.</summary>
        Friend ReadOnly Property Number As Long

        Friend ReadOnly Property Whole As String

        ''' <summary>What a row draws.</summary>
        Public ReadOnly Property Text As String

        Public Overrides Function ToString() As String
            Return Text
        End Function

    End Class

    ''' <summary>The bounded line list the log view binds to: new lines at the end, the oldest dropped once the limit
    ''' is reached. A small change is reported line by line, so the rows on screen and the focused one survive it; a
    ''' large one is reported as one reset, because thousands of notices cost more than drawing the screen again.
    ''' UI thread only.</summary>
    Friend NotInheritable Class LogBuffer
        Implements IList, INotifyCollectionChanged, INotifyPropertyChanged

        ''' <summary>The most lines gone and come that are still reported one by one.</summary>
        Friend Const OneByOneLimit As Integer = 200

        Private Const CompactAfter As Integer = 1024

        ' The places before _first held dropped lines; they are cut away in one go now and then.
        Private ReadOnly _lines As New List(Of LogLine)()
        Private _first As Integer
        Private _limit As Integer
        Private _nextNumber As Long

        Public Event CollectionChanged As NotifyCollectionChangedEventHandler Implements INotifyCollectionChanged.CollectionChanged
        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

        Friend Sub New(limit As Integer)
            If limit < 1 Then Throw New ArgumentOutOfRangeException(NameOf(limit))
            _limit = limit
        End Sub

        Friend ReadOnly Property Limit As Integer
            Get
                Return _limit
            End Get
        End Property

        Public ReadOnly Property Count As Integer Implements ICollection.Count
            Get
                Return _lines.Count - _first
            End Get
        End Property

        Friend ReadOnly Property Line(index As Integer) As LogLine
            Get
                If index < 0 OrElse index >= Count Then Throw New ArgumentOutOfRangeException(NameOf(index))
                Return _lines(_first + index)
            End Get
        End Property

        ''' <summary>The held lines, oldest first, whole.</summary>
        Friend Function WholeLines() As IEnumerable(Of String)
            Return Enumerable.Range(0, Count).Select(Function(i) _lines(_first + i).Whole)
        End Function

        ''' <summary>Adds these lines at the end.</summary>
        ''' <returns>How many of the lines held before this call are gone from the start.</returns>
        Friend Function Append(texts As IReadOnlyList(Of String)) As Integer
            Dim incoming As Integer = Math.Min(texts.Count, _limit)
            If incoming = 0 Then Return 0
            Dim skipped As Integer = texts.Count - incoming
            Dim gone As Integer = Math.Min(Count, Math.Max(0, Count + incoming - _limit))
            Dim oneByOne As Boolean = gone + incoming <= OneByOneLimit

            For i As Integer = 1 To gone
                Dim dropped As LogLine = DropFirst()
                If oneByOne Then
                    RaiseEvent CollectionChanged(Me, New NotifyCollectionChangedEventArgs(
                        NotifyCollectionChangedAction.Remove, DirectCast(dropped, Object), 0))
                End If
            Next
            For i As Integer = skipped To texts.Count - 1
                Dim added As New LogLine(_nextNumber, texts(i))
                _nextNumber += 1
                _lines.Add(added)
                If oneByOne Then
                    RaiseEvent CollectionChanged(Me, New NotifyCollectionChangedEventArgs(
                        NotifyCollectionChangedAction.Add, DirectCast(added, Object), Count - 1))
                End If
            Next

            If Not oneByOne Then RaiseReset()
            RaiseCount()
            Return gone
        End Function

        ''' <returns>How many held lines the new limit dropped from the start.</returns>
        Friend Function SetLimit(limit As Integer) As Integer
            If limit < 1 Then Throw New ArgumentOutOfRangeException(NameOf(limit))
            _limit = limit
            Dim gone As Integer = Math.Max(0, Count - limit)
            If gone = 0 Then Return 0
            For i As Integer = 1 To gone
                DropFirst()
            Next
            RaiseReset()
            RaiseCount()
            Return gone
        End Function

        Friend Sub Clear()
            If Count = 0 Then Return
            _lines.Clear()
            _first = 0
            RaiseReset()
            RaiseCount()
        End Sub

        Private Function DropFirst() As LogLine
            Dim dropped As LogLine = _lines(_first)
            _lines(_first) = Nothing
            _first += 1
            If _first >= CompactAfter AndAlso _first * 2 >= _lines.Count Then
                _lines.RemoveRange(0, _first)
                _first = 0
            End If
            Return dropped
        End Function

        Private Sub RaiseReset()
            RaiseEvent CollectionChanged(Me, New NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset))
        End Sub

        Private Sub RaiseCount()
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Count)))
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs("Item[]"))
        End Sub

        ''' <summary>A line's place, from its number: the selection of a ten-thousand-line list is looked up without a
        ''' search.</summary>
        Public Function IndexOf(value As Object) As Integer Implements IList.IndexOf
            Dim wanted As LogLine = TryCast(value, LogLine)
            If wanted Is Nothing OrElse Count = 0 Then Return -1
            Dim at As Long = wanted.Number - _lines(_first).Number
            If at < 0 OrElse at >= Count Then Return -1
            Return If(_lines(_first + CInt(at)) Is wanted, CInt(at), -1)
        End Function

        Public Function Contains(value As Object) As Boolean Implements IList.Contains
            Return IndexOf(value) >= 0
        End Function

        Public Function GetEnumerator() As IEnumerator Implements IEnumerable.GetEnumerator
            Return Enumerable.Range(0, Count).Select(Function(i) _lines(_first + i)).GetEnumerator()
        End Function

        Public Sub CopyTo(array As Array, index As Integer) Implements ICollection.CopyTo
            For i As Integer = 0 To Count - 1
                array.SetValue(_lines(_first + i), index + i)
            Next
        End Sub

        Default Public Property Item(index As Integer) As Object Implements IList.Item
            Get
                Return Line(index)
            End Get
            Set(value As Object)
                Throw New NotSupportedException()
            End Set
        End Property

        Public ReadOnly Property IsReadOnly As Boolean Implements IList.IsReadOnly
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property IsFixedSize As Boolean Implements IList.IsFixedSize
            Get
                Return False
            End Get
        End Property

        Public ReadOnly Property IsSynchronized As Boolean Implements ICollection.IsSynchronized
            Get
                Return False
            End Get
        End Property

        Public ReadOnly Property SyncRoot As Object Implements ICollection.SyncRoot
            Get
                Return _lines
            End Get
        End Property

        Private Function AddItem(value As Object) As Integer Implements IList.Add
            Throw New NotSupportedException()
        End Function

        Private Sub ClearItems() Implements IList.Clear
            Throw New NotSupportedException()
        End Sub

        Private Sub Insert(index As Integer, value As Object) Implements IList.Insert
            Throw New NotSupportedException()
        End Sub

        Private Sub Remove(value As Object) Implements IList.Remove
            Throw New NotSupportedException()
        End Sub

        Private Sub RemoveAt(index As Integer) Implements IList.RemoveAt
            Throw New NotSupportedException()
        End Sub

    End Class

End Namespace
