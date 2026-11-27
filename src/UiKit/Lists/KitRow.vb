Imports System.ComponentModel
Imports Fms.UiKit.Model

Namespace Lists
    Public NotInheritable Class KitCell
        Implements INotifyPropertyChanged

        Private _text As String

        Friend Sub New(columnId As String, text As String, secondary As String, glyph As String,
                       tone As Tone, isLtr As Boolean, canEdit As Boolean, sortKey As IComparable)
            Me.ColumnId = columnId
            _text = text
            Me.Secondary = secondary
            Me.Glyph = glyph
            Me.Tone = tone
            Me.IsLtr = isLtr
            Me.CanEdit = canEdit
            Me.SortKey = sortKey
        End Sub

        Public ReadOnly Property ColumnId As String
        Public ReadOnly Property Text As String
            Get
                Return _text
            End Get
        End Property
        Public ReadOnly Property Secondary As String
        Public ReadOnly Property Glyph As String
        Public ReadOnly Property Tone As Tone
        Public ReadOnly Property IsLtr As Boolean
        Public ReadOnly Property CanEdit As Boolean
        Friend ReadOnly Property SortKey As IComparable

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

        Friend Sub SetText(text As String)
            If String.Equals(_text, text, StringComparison.Ordinal) Then Return
            _text = text
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Me.Text)))
        End Sub
    End Class

    Public NotInheritable Class KitRow
        Implements INotifyPropertyChanged

        Private _cells As IReadOnlyList(Of KitCell)
        Private _tone As Tone
        Private _checked As Boolean?
        Private _source As Object
        Private _isMarked As Boolean
        Private _isCollapsed As Boolean

        Friend Sub New(key As String, cells As IReadOnlyList(Of KitCell), tone As Tone,
                       isChecked As Boolean?, source As Object, Optional isGroup As Boolean = False,
                       Optional groupCaption As String = Nothing, Optional groupCount As Integer = 0,
                       Optional isCollapsed As Boolean = False)
            If key Is Nothing Then Throw New ArgumentNullException(NameOf(key))
            Me.Key = key
            _cells = cells
            _tone = tone
            _checked = isChecked
            _source = source
            Me.IsGroup = isGroup
            Me.GroupCaption = groupCaption
            Me.GroupCount = groupCount
            _isCollapsed = isCollapsed
        End Sub

        Public ReadOnly Property Key As String
        Public ReadOnly Property Cells As IReadOnlyList(Of KitCell)
            Get
                Return _cells
            End Get
        End Property
        Public ReadOnly Property Tone As Tone
            Get
                Return _tone
            End Get
        End Property
        Public ReadOnly Property IsGroup As Boolean
        Public ReadOnly Property GroupCaption As String
        Public ReadOnly Property GroupCount As Integer
        Public ReadOnly Property IsCollapsed As Boolean
            Get
                Return _isCollapsed
            End Get
        End Property
        Public Property IsChecked As Boolean?
            Get
                Return _checked
            End Get
            Set(value As Boolean?)
                If Nullable.Equals(_checked, value) Then Return
                _checked = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsChecked)))
            End Set
        End Property
        Public ReadOnly Property IsMarked As Boolean
            Get
                Return _isMarked
            End Get
        End Property
        Public ReadOnly Property ToolTip As String
        Friend ReadOnly Property Source As Object
            Get
                Return _source
            End Get
        End Property

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

        Friend Sub SetMarked(marked As Boolean)
            If _isMarked = marked Then Return
            _isMarked = marked
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsMarked)))
        End Sub

        Friend Sub SetCollapsed(collapsed As Boolean)
            If _isCollapsed = collapsed Then Return
            _isCollapsed = collapsed
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(IsCollapsed)))
        End Sub

        Public Function Cell(columnId As String) As KitCell
            Return _cells.FirstOrDefault(Function(item) String.Equals(item.ColumnId, columnId, StringComparison.Ordinal))
        End Function

        Friend Sub CopyFrom(fresh As KitRow)
            _source = fresh.Source
            _cells = fresh.Cells
            Dim toneChanged As Boolean = _tone <> fresh.Tone
            _tone = fresh.Tone
            IsChecked = fresh.IsChecked
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Cells)))
            If toneChanged Then RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Tone)))
        End Sub
    End Class
End Namespace
