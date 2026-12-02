#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

''' <summary>Host-free list model holding source rows, sorted display order and identity lookup for the file panel (slice 23-D).</summary>
Friend NotInheritable Class PanelListModel

    Private ReadOnly _rows As New List(Of PanelFileRow)()
    Private ReadOnly _rowByIdentity As Dictionary(Of String, PanelFileRow)
    Private _display As List(Of PanelFileRow) = New List(Of PanelFileRow)()
    Private _sortColumn As PanelSortColumn = PanelSortColumn.None
    Private _sortDescending As Boolean

    Friend Sub New(identityComparer As IEqualityComparer(Of String))
        _rowByIdentity = New Dictionary(Of String, PanelFileRow)(If(identityComparer, StringComparer.OrdinalIgnoreCase))
    End Sub

    Friend ReadOnly Property Rows As IReadOnlyList(Of PanelFileRow)
        Get
            Return _rows
        End Get
    End Property

    Friend ReadOnly Property Display As IReadOnlyList(Of PanelFileRow)
        Get
            Return _display
        End Get
    End Property

    Friend ReadOnly Property SortColumn As PanelSortColumn
        Get
            Return _sortColumn
        End Get
    End Property

    Friend ReadOnly Property SortDescending As Boolean
        Get
            Return _sortDescending
        End Get
    End Property

    Friend Event Changed As EventHandler

    Friend Sub Load(source As IEnumerable(Of PanelFileRow))
        _rows.Clear()
        _rowByIdentity.Clear()
        If source IsNot Nothing Then
            For Each row As PanelFileRow In source
                If row Is Nothing Then Continue For
                _rows.Add(row)
                _rowByIdentity(row.Identity) = row
            Next
        End If
        Rebuild()
    End Sub

    Friend Sub SetSort(column As PanelSortColumn, descending As Boolean)
        _sortColumn = column
        _sortDescending = descending
        Rebuild()
    End Sub

    Friend Function Find(identity As String) As PanelFileRow
        If String.IsNullOrEmpty(identity) Then Return Nothing
        Dim found As PanelFileRow = Nothing
        If _rowByIdentity.TryGetValue(identity, found) Then Return found
        Return Nothing
    End Function

    Friend Function RemovePaths(gone As IEnumerable(Of String)) As Integer
        If gone Is Nothing Then Return 0
        Dim goneSet As New HashSet(Of String)(gone, StringComparer.OrdinalIgnoreCase)
        If goneSet.Count = 0 Then Return 0
        Dim removed As Integer = _rows.RemoveAll(Function(r) goneSet.Contains(r.Path))
        If removed = 0 Then Return 0
        _rowByIdentity.Clear()
        For Each row As PanelFileRow In _rows
            _rowByIdentity(row.Identity) = row
        Next
        Rebuild()
        Return removed
    End Function

    Friend Function MissingMetadata(limit As Integer) As List(Of PanelFileRow)
        If limit <= 0 Then Return New List(Of PanelFileRow)()
        Return _rows.Where(Function(r) Not r.HasMetadata).Take(limit).ToList()
    End Function

    Private Sub Rebuild()
        _display = PanelSort.Order(_rows, _sortColumn, _sortDescending)
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

End Class
#End If
