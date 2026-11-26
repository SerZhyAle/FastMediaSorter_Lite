Imports System.Threading
Imports System.Threading.Tasks

Namespace Model

    Public Enum ColumnTrim
        [End] = 0
        Middle = 1
        Wrap = 2
    End Enum

    Public Enum ColumnAlign
        Start = 0
        [End] = 1
        Center = 2
    End Enum

    Public NotInheritable Class ListColumn(Of TRow)
        Private _minWidth As Integer = 60
        Private _maxWidth As Integer
        Private _weight As Double = 1
        Private _maxLines As Integer = 1

        Public Sub New(id As String, header As String, text As Func(Of TRow, String))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            If header Is Nothing Then Throw New ArgumentNullException(NameOf(header))
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            Me.Header = header
            Me.Text = text
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Header As String
        Public ReadOnly Property Text As Func(Of TRow, String)
        Public Property Secondary As Func(Of TRow, String)
        Public Property MinWidth As Integer
            Get
                Return _minWidth
            End Get
            Set(value As Integer)
                If value < 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _minWidth = value
            End Set
        End Property
        Public Property MaxWidth As Integer
            Get
                Return _maxWidth
            End Get
            Set(value As Integer)
                If value < 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _maxWidth = value
            End Set
        End Property
        Public Property Weight As Double
            Get
                Return _weight
            End Get
            Set(value As Double)
                If Not Double.IsFinite(value) OrElse value < 0 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _weight = value
            End Set
        End Property
        Public Property Priority As Integer
        Public Property DefaultVisible As Boolean = True
        Public Property Required As Boolean
        Public Property Trim As ColumnTrim = ColumnTrim.End
        Public Property MaxLines As Integer
            Get
                Return _maxLines
            End Get
            Set(value As Integer)
                If value < 1 OrElse value > 4 Then Throw New ArgumentOutOfRangeException(NameOf(value))
                _maxLines = value
            End Set
        End Property
        Public Property Align As ColumnAlign = ColumnAlign.Start
        Public Property Glyph As Func(Of TRow, String)
        Public Property Tone As Func(Of TRow, Tone)
        Public Property Sortable As Boolean = True
        Public Property SortKey As Func(Of TRow, IComparable)
        Public Property LtrValue As Boolean
        Public Property LazyText As Func(Of TRow, CancellationToken, Task(Of String))
        Public Property Editor As CellEditor(Of TRow)
    End Class

    Public MustInherit Class CellEditor(Of TRow)
        Public Property CanEdit As Func(Of TRow, Boolean)
        Public Property DisabledReason As Func(Of TRow, String)
    End Class

    Public NotInheritable Class TextCellEditor(Of TRow)
        Inherits CellEditor(Of TRow)
        Public Property Initial As Func(Of TRow, String)
        Public Property SelectStem As Boolean
        Public Property Check As Func(Of TRow, String, String)
        Public Property Commit As Func(Of TRow, String, Task(Of String))
    End Class

    Public NotInheritable Class ChoiceCellEditor(Of TRow)
        Inherits CellEditor(Of TRow)
        Public Property Choices As Func(Of TRow, ChoiceItem())
        Public Property Selected As Func(Of TRow, String)
        Public Property Commit As Func(Of TRow, String, Task(Of String))
    End Class

    Public NotInheritable Class ShortcutCellEditor(Of TRow)
        Inherits CellEditor(Of TRow)
        Public Property Format As Func(Of KeyChord, String)
        Public Property Check As Func(Of TRow, String, String)
        Public Property Commit As Func(Of TRow, String, Task(Of String))
    End Class

End Namespace
