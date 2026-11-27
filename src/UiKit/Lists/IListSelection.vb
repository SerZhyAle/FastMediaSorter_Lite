Namespace Lists

    ''' <summary>The selection of one list, by row key. Read and changed by commands and by a hand-written body.</summary>
    Public Interface IListSelection
        ReadOnly Property Keys As IReadOnlyList(Of String)
        ReadOnly Property CursorKey As String
        ReadOnly Property MarkedKeys As IReadOnlyList(Of String)
        Sub [Select](keys As IEnumerable(Of String))
        Sub SelectAll()
        Sub Clear()
        Sub Invert()
        Sub SetMark(key As String, marked As Boolean)
        Event Changed As EventHandler
    End Interface

End Namespace
