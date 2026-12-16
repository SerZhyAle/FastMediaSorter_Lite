Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Lists

    ''' <summary>Reads and writes Host.ListState for one list; turns the stored state into what the list uses.</summary>
    Friend NotInheritable Class ListStateStore

        Private ReadOnly _host As IKitHost
        Private ReadOnly _stateId As String
        Private ReadOnly _source As IListSource
        Private ReadOnly _columnById As Dictionary(Of String, ColumnInfo)
        Private _state As ListState

        Friend Sub New(host As IKitHost, stateId As String, source As IListSource)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            _host = host
            _stateId = stateId
            _source = source
            _columnById = source.Columns.ToDictionary(Function(c) c.Id, StringComparer.Ordinal)

            Dim loaded As ListState = Nothing
            If Not String.IsNullOrEmpty(stateId) AndAlso host IsNot Nothing Then
                loaded = host.LoadListState(stateId, source.Spec.Id)
            End If
            _state = Normalize(loaded)
        End Sub

        Friend ReadOnly Property State As ListState
            Get
                Return _state
            End Get
        End Property

        Friend Event Changed As EventHandler

        ''' <summary>The visible column ids in drawing order: the stored set without unknown ids, with every
        ''' Required column added back; the declared DefaultVisible set when nothing is stored.</summary>
        Friend Function VisibleColumns() As IReadOnlyList(Of String)
            Dim visibleSet As New HashSet(Of String)(StringComparer.Ordinal)
            If _state.Visible IsNot Nothing AndAlso _state.Visible.Length > 0 Then
                For Each id As String In _state.Visible
                    If _columnById.ContainsKey(id) Then visibleSet.Add(id)
                Next
            Else
                For Each col As ColumnInfo In _source.Columns
                    If col.DefaultVisible Then visibleSet.Add(col.Id)
                Next
            End If

            For Each col As ColumnInfo In _source.Columns
                If col.Required Then visibleSet.Add(col.Id)
            Next

            Dim ordered As New List(Of String)(_source.Columns.Count)
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            If _source.Spec.Sizing = ColumnSizing.User AndAlso _state.Order IsNot Nothing Then
                For Each id As String In _state.Order
                    If visibleSet.Contains(id) AndAlso seen.Add(id) Then
                        ordered.Add(id)
                    End If
                Next
            End If
            For Each col As ColumnInfo In _source.Columns
                If visibleSet.Contains(col.Id) AndAlso seen.Add(col.Id) Then
                    ordered.Add(col.Id)
                End If
            Next

            If ordered.Count = 0 AndAlso _source.Columns.Count > 0 Then
                ordered.Add(_source.Columns(0).Id)
            End If
            Return ordered
        End Function

        Friend Sub SetVisible(columnId As String, visible As Boolean)
            Dim col As ColumnInfo = Nothing
            If String.IsNullOrEmpty(columnId) OrElse Not _columnById.TryGetValue(columnId, col) Then Return
            If col.Required AndAlso Not visible Then Return

            Dim current As New HashSet(Of String)(VisibleColumns(), StringComparer.Ordinal)
            Dim changedAny As Boolean = If(visible, current.Add(columnId), current.Remove(columnId))
            If Not changedAny Then Return

            _state.Visible = _source.Columns.Where(Function(c) current.Contains(c.Id)).
                Select(Function(c) c.Id).ToArray()
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub SetSort(columnId As String, descending As Boolean)
            If Not String.IsNullOrEmpty(columnId) AndAlso Not _columnById.ContainsKey(columnId) Then Return
            If String.Equals(_state.SortColumn, columnId, StringComparison.Ordinal) AndAlso _state.SortDescending = descending Then
                Return
            End If
            _state.SortColumn = columnId
            _state.SortDescending = descending
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub SetFacet(facetId As String, choiceId As String)
            If String.IsNullOrEmpty(facetId) Then Return
            If _state.Facets Is Nothing Then
                _state.Facets = New Dictionary(Of String, String)(StringComparer.Ordinal)
            End If
            Dim normalized As String = If(choiceId, "")
            Dim prev As String = Nothing
            If _state.Facets.TryGetValue(facetId, prev) AndAlso String.Equals(prev, normalized, StringComparison.Ordinal) Then
                Return
            End If
            If String.IsNullOrEmpty(normalized) Then
                _state.Facets.Remove(facetId)
            Else
                _state.Facets(facetId) = normalized
            End If
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub SetPresentation(value As ListPresentation)
            Dim text As String = value.ToString()
            If String.Equals(_state.Presentation, text, StringComparison.Ordinal) Then Return
            _state.Presentation = text
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Function CurrentPresentation() As ListPresentation
            Dim parsed As ListPresentation
            If Not String.IsNullOrEmpty(_state.Presentation) AndAlso
               [Enum].TryParse(Of ListPresentation)(_state.Presentation, True, parsed) AndAlso
               ((_source.Spec.Presentations And parsed) <> 0) Then
                Return parsed
            End If
            Return _source.Spec.DefaultPresentation
        End Function

        ''' <summary>Writes the stored state once; a column drag applies widths live with persist = False and calls this on mouse up.</summary>
        Friend Sub Flush()
            Save()
        End Sub

        Friend Sub SetWidth(columnId As String, width As Double, Optional persist As Boolean = True)
            If _source.Spec.Sizing <> ColumnSizing.User Then Return
            If String.IsNullOrEmpty(columnId) OrElse Not _columnById.ContainsKey(columnId) Then Return
            If _state.Widths Is Nothing Then
                _state.Widths = New Dictionary(Of String, Double)(StringComparer.Ordinal)
            End If
            Dim clamped As Double = Math.Max(1.0, width)
            _state.Widths(columnId) = clamped
            If persist Then Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub SetOrder(order As IReadOnlyList(Of String))
            If _source.Spec.Sizing <> ColumnSizing.User Then Return
            Dim nextOrder As New List(Of String)(_source.Columns.Count)
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            If order IsNot Nothing Then
                For Each id As String In order
                    If _columnById.ContainsKey(id) AndAlso seen.Add(id) Then
                        nextOrder.Add(id)
                    End If
                Next
            End If
            For Each col As ColumnInfo In _source.Columns
                If seen.Add(col.Id) Then nextOrder.Add(col.Id)
            Next
            _state.Order = nextOrder.ToArray()
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        ''' <summary>The stored size of the details pane on the given side, in logical units; 0 = automatic.</summary>
        Friend Function DetailsSizeUnits(beside As Boolean) As Double
            Return If(beside, _state.DetailsWidthUnits, _state.DetailsHeightUnits)
        End Function

        ''' <summary>Remembers the size the person gave the details pane; 0 gives the automatic size back. The list
        ''' itself does not change, so Changed is not raised.</summary>
        Friend Sub SetDetailsSize(beside As Boolean, units As Double)
            Dim value = CleanSize(units)
            If value = DetailsSizeUnits(beside) Then Return
            If beside Then
                _state.DetailsWidthUnits = value
            Else
                _state.DetailsHeightUnits = value
            End If
            Save()
        End Sub

        Private Shared Function CleanSize(units As Double) As Double
            Return If(Double.IsNaN(units) OrElse Double.IsInfinity(units) OrElse units <= 0, 0.0, units)
        End Function

        ' Resets the columns, the sort and the facets; the border beside them has its own way back (the handle).
        Friend Sub Reset()
            Dim kept = _state
            _state = BuildDefaults()
            _state.DetailsHeightUnits = kept.DetailsHeightUnits
            _state.DetailsWidthUnits = kept.DetailsWidthUnits
            Save()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Private Function Normalize(loaded As ListState) As ListState
            Dim defaults = BuildDefaults()
            If loaded Is Nothing Then Return defaults

            Dim sanitized As New ListState With {
                .SortColumn = If(Not String.IsNullOrEmpty(loaded.SortColumn) AndAlso _columnById.ContainsKey(loaded.SortColumn),
                                 loaded.SortColumn, defaults.SortColumn),
                .SortDescending = If(Not String.IsNullOrEmpty(loaded.SortColumn) AndAlso _columnById.ContainsKey(loaded.SortColumn),
                                     loaded.SortDescending, defaults.SortDescending),
                .Presentation = If(String.IsNullOrEmpty(loaded.Presentation), defaults.Presentation, loaded.Presentation),
                .Facets = New Dictionary(Of String, String)(StringComparer.Ordinal),
                .DetailsHeightUnits = CleanSize(loaded.DetailsHeightUnits),
                .DetailsWidthUnits = CleanSize(loaded.DetailsWidthUnits)
            }

            If loaded.Visible IsNot Nothing AndAlso loaded.Visible.Length > 0 Then
                Dim setIds As New HashSet(Of String)(StringComparer.Ordinal)
                For Each id As String In loaded.Visible
                    If _columnById.ContainsKey(id) Then setIds.Add(id)
                Next
                For Each col As ColumnInfo In _source.Columns
                    If col.Required Then setIds.Add(col.Id)
                Next
                sanitized.Visible = _source.Columns.Where(Function(c) setIds.Contains(c.Id)).
                    Select(Function(c) c.Id).ToArray()
            Else
                sanitized.Visible = defaults.Visible
            End If

            If loaded.Facets IsNot Nothing Then
                Dim validFacets = New HashSet(Of String)(_source.FacetIds, StringComparer.Ordinal)
                For Each kv As KeyValuePair(Of String, String) In loaded.Facets
                    If validFacets.Contains(kv.Key) AndAlso Not String.IsNullOrEmpty(kv.Value) Then
                        sanitized.Facets(kv.Key) = kv.Value
                    End If
                Next
            End If

            If _source.Spec.Sizing = ColumnSizing.User Then
                If loaded.Order IsNot Nothing Then
                    sanitized.Order = loaded.Order.Where(Function(id) _columnById.ContainsKey(id)).Distinct(StringComparer.Ordinal).ToArray()
                End If
                If loaded.Widths IsNot Nothing Then
                    Dim w As New Dictionary(Of String, Double)(StringComparer.Ordinal)
                    For Each kv As KeyValuePair(Of String, Double) In loaded.Widths
                        If _columnById.ContainsKey(kv.Key) AndAlso kv.Value > 0 Then
                            w(kv.Key) = kv.Value
                        End If
                    Next
                    If w.Count > 0 Then sanitized.Widths = w
                End If
            End If

            Return sanitized
        End Function

        Private Function BuildDefaults() As ListState
            Return New ListState With {
                .Visible = _source.Columns.Where(Function(c) c.DefaultVisible OrElse c.Required).
                    Select(Function(c) c.Id).ToArray(),
                .SortColumn = _source.Spec.DefaultSort,
                .SortDescending = _source.Spec.DefaultSortDescending,
                .Order = Nothing,
                .Widths = Nothing,
                .Presentation = _source.Spec.DefaultPresentation.ToString(),
                .Facets = New Dictionary(Of String, String)(StringComparer.Ordinal)
            }
        End Function

        Private Sub Save()
            If String.IsNullOrEmpty(_stateId) OrElse _host Is Nothing Then Return
            If _source.Spec.Sizing = ColumnSizing.Computed Then
                _state.Order = Nothing
                _state.Widths = Nothing
            End If
            _host.SaveListState(_stateId, _source.Spec.Id, _state)
        End Sub

    End Class

End Namespace
